using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;

[BepInPlugin("com.happyfusang.smiley", "Happy Fusang", "1.5.0")]
public class HappyFusangPlugin : BaseUnityPlugin
{
    private ConfigEntry<string> imagePath = null!;
    private ConfigEntry<string> sceneName = null!;
    private ConfigEntry<string> targetPath = null!;
    private string pluginDirectory = "";
    private Texture2D? image;
    private sealed class Surface
    {
        public Renderer Renderer = null!;
        public Material[] Original = null!;
        public Material[] Replacement = null!;
        public MaterialPropertyBlock Properties = null!;
        public Texture2D? Projected;
        public Vector3 Front;
        public Vector3 Right;
    }
    private readonly List<Surface> surfaces = new List<Surface>();
    private float scanTimer;
    private float orientationTimer;
    private bool selectorOpen;
    private string[] availableImages = Array.Empty<string>();
    private Vector2 scroll;
    private string status = "";

    private void Awake()
    {
        pluginDirectory = Path.GetDirectoryName(typeof(HappyFusangPlugin).Assembly.Location) ?? Paths.PluginPath;
        imagePath = Config.Bind("General", "ImagePath", "HappyFusang.png",
            "PNG or JPG path, relative to the DLL directory or absolute. F9 opens the image selector.");
        sceneName = Config.Bind("Target", "Scene", "A11_S0_Boss_YiGung",
            "Scene name fragment for the Eigong arena.");
        targetPath = Config.Bind("Target", "HierarchySuffix", "STGiantBall/Ball",
            "Parent hierarchy suffix of the two white ball surfaces.");
        if (targetPath.Value == "STGiantBall/Ball/Mesh_WhiteBall" ||
            targetPath.Value == "STGiantBall/Ball/WhiteBall")
            targetPath.Value = "STGiantBall/Ball";
        try { Directory.CreateDirectory(Path.Combine(pluginDirectory, "Images")); }
        catch (Exception e) { Logger.LogWarning("Could not create Images folder: " + e.Message); }
        LoadImage(imagePath.Value);
        Logger.LogInfo("Happy Fusang loaded. Press F9 to select an image.");
    }

    private bool LoadImage(string path)
    {
        Texture2D? next = null;
        try
        {
            string fullPath = Path.IsPathRooted(path) ? path : Path.Combine(pluginDirectory, path);
            if (!File.Exists(fullPath))
            {
                status = "Image not found: " + path;
                Logger.LogWarning(status);
                return false;
            }
            next = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!ImageConversion.LoadImage(next, File.ReadAllBytes(fullPath)))
                throw new InvalidDataException("Unsupported image data.");
            next.name = "HappyFusang_Image";
            next.wrapMode = TextureWrapMode.Repeat;
            next.filterMode = FilterMode.Bilinear;
            var previous = image;
            image = next;
            foreach (var surface in surfaces)
                ProjectImage(surface);
            if (previous != null) Destroy(previous);
            status = "Selected: " + path;
            Logger.LogInfo(status);
            return true;
        }
        catch (Exception e)
        {
            if (next != null) Destroy(next);
            status = "Could not load image: " + e.Message;
            Logger.LogWarning(status);
            return false;
        }
    }

    private static string HierarchyPath(Transform transform)
    {
        string path = transform.name;
        while (transform.parent != null)
        {
            transform = transform.parent;
            path = transform.name + "/" + path;
        }
        return path;
    }

    private bool InScene(Component component)
    {
        var scene = component.gameObject.scene;
        return scene.IsValid() && scene.isLoaded &&
            (string.IsNullOrEmpty(sceneName.Value) ||
             scene.name.IndexOf(sceneName.Value, StringComparison.OrdinalIgnoreCase) >= 0);
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.F9))
        {
            selectorOpen = !selectorOpen;
            if (selectorOpen) RefreshImages();
        }
        if (Input.GetKeyDown(KeyCode.F8))
            DumpCandidates();

        if (surfaces.Count > 0 && surfaces.All(s => s.Renderer != null && InScene(s.Renderer)))
        {
            orientationTimer += Time.unscaledDeltaTime;
            if (orientationTimer >= 1f)
            {
                orientationTimer = 0f;
                foreach (var surface in surfaces)
                {
                    GetViewBasis(surface.Renderer, out var front, out var right, out _);
                    if (Vector3.Angle(front, surface.Front) > 3f ||
                        Vector3.Angle(right, surface.Right) > 3f)
                        ProjectImage(surface);
                }
            }
            return;
        }
        if (surfaces.Count > 0) Restore();
        if (image == null) return;
        scanTimer += Time.unscaledDeltaTime;
        if (scanTimer < 2f) return;
        scanTimer = 0f;
        if (string.IsNullOrWhiteSpace(targetPath.Value)) return;
        foreach (var renderer in FindObjectsOfType<Renderer>(true))
        {
            if (!(renderer is MeshRenderer || renderer is SkinnedMeshRenderer) || !InScene(renderer)) continue;
            string path = HierarchyPath(renderer.transform);
            if (path.EndsWith("/" + targetPath.Value.TrimEnd('/') + "/WhiteBall", StringComparison.OrdinalIgnoreCase) ||
                path.EndsWith("/" + targetPath.Value.TrimEnd('/') + "/Mesh_WhiteBall", StringComparison.OrdinalIgnoreCase))
                Apply(renderer);
        }
    }

    private static void SetSurfaceProperties(Surface surface, Texture2D texture)
    {
        if (surface.Renderer == null) return;
        var properties = new MaterialPropertyBlock();
        surface.Renderer.GetPropertyBlock(properties);
        properties.SetTexture("_MainTex", texture);
        surface.Renderer.SetPropertyBlock(properties);
    }

    private static void GetViewBasis(Renderer renderer, out Vector3 front, out Vector3 right, out Vector3 up)
    {
        var camera = Camera.main;
        front = camera == null ? Vector3.back :
            camera.orthographic ? -camera.transform.forward :
            (camera.transform.position - renderer.transform.position).normalized;
        if (front.sqrMagnitude < 0.5f) front = Vector3.back;
        Vector3 cameraRight = camera == null ? Vector3.right : camera.transform.right;
        right = Vector3.ProjectOnPlane(cameraRight, front).normalized;
        if (right.sqrMagnitude < 0.5f)
            right = Vector3.Cross(front, Vector3.up).normalized;
        up = Vector3.Cross(right, front).normalized;
    }

    private void ProjectImage(Surface surface)
    {
        if (image == null || surface.Renderer == null) return;
        GetViewBasis(surface.Renderer, out var front, out var right, out var up);
        const int width = 1024;
        const int height = 512;
        var source = image.GetPixels32();
        var pixels = new Color32[width * height];
        bool skinned = surface.Renderer is SkinnedMeshRenderer;
        Transform transform = surface.Renderer.transform;
        Vector3 axisX = transform.TransformVector(Vector3.right);
        Vector3 axisY = transform.TransformVector(Vector3.up);
        Vector3 axisZ = transform.TransformVector(Vector3.forward);
        var cos = new float[width];
        var sin = new float[width];
        for (int x = 0; x < width; x++)
        {
            float longitude = (x + 0.5f) / width * 2f * Mathf.PI;
            cos[x] = Mathf.Cos(longitude);
            sin[x] = Mathf.Sin(longitude);
        }
        for (int y = 0; y < height; y++)
        {
            float v = (y + 0.5f) / height;
            float latitude = (v - 0.5f) * Mathf.PI;
            float ring = skinned ? Mathf.Sin(v * Mathf.PI) : Mathf.Cos(latitude);
            float pole = skinned ? Mathf.Cos(v * Mathf.PI) : Mathf.Sin(latitude);
            for (int x = 0; x < width; x++)
            {
                float a = cos[x] * ring;
                float b = sin[x] * ring;
                // The two game spheres use different UV pole axes.
                Vector3 direction = (skinned
                    ? axisX * a + axisY * b + axisZ * pole
                    : axisX * a + axisY * pole + axisZ * b).normalized;
                float horizontal = Vector3.Dot(direction, right);
                float vertical = Mathf.Clamp(Vector3.Dot(direction, up), -1f, 1f);
                float depth = Mathf.Abs(Vector3.Dot(direction, front));
                float uImage = 0.5f + Mathf.Atan2(horizontal, depth) / Mathf.PI;
                float vImage = 0.5f + Mathf.Asin(vertical) / Mathf.PI;
                pixels[y * width + x] = SampleImage(source, image.width, image.height, uImage, vImage);
            }
        }
        var projected = new Texture2D(width, height, TextureFormat.RGBA32, false);
        projected.name = "HappyFusang_Projected";
        projected.wrapMode = TextureWrapMode.Clamp;
        projected.filterMode = FilterMode.Bilinear;
        projected.SetPixels32(pixels);
        projected.Apply(false);
        foreach (var material in surface.Replacement)
            if (material != null) material.mainTexture = projected;
        SetSurfaceProperties(surface, projected);
        if (surface.Projected != null) Destroy(surface.Projected);
        surface.Projected = projected;
        surface.Front = front;
        surface.Right = right;
    }

    private static Color32 SampleImage(Color32[] pixels, int width, int height, float u, float v)
    {
        float x = Mathf.Clamp01(u) * (width - 1);
        float y = Mathf.Clamp01(v) * (height - 1);
        int x0 = (int)x, y0 = (int)y;
        int x1 = Mathf.Min(x0 + 1, width - 1), y1 = Mathf.Min(y0 + 1, height - 1);
        Color bottom = Color.Lerp(pixels[y0 * width + x0], pixels[y0 * width + x1], x - x0);
        Color top = Color.Lerp(pixels[y1 * width + x0], pixels[y1 * width + x1], x - x0);
        return Color.Lerp(bottom, top, y - y0);
    }

    private void Apply(Renderer renderer)
    {
        if (image == null) return;
        Shader shader = Shader.Find("Unlit/Texture");
        if (shader == null) shader = Shader.Find("Unlit/Transparent");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        if (shader == null)
        {
            Logger.LogWarning("No unlit texture shader available.");
            return;
        }
        var originals = renderer.sharedMaterials;
        var replacements = new Material[originals.Length];
        for (int i = 0; i < originals.Length; i++)
        {
            var material = new Material(shader);
            material.name = "HappyFusang_Orb";
            material.mainTexture = image;
            replacements[i] = material;
        }
        var properties = new MaterialPropertyBlock();
        renderer.GetPropertyBlock(properties);
        var surface = new Surface
        {
            Renderer = renderer,
            Original = originals,
            Replacement = replacements,
            Properties = properties
        };
        surfaces.Add(surface);
        renderer.sharedMaterials = replacements;
        ProjectImage(surface);
        Logger.LogInfo("Wrapped image onto: " + HierarchyPath(renderer.transform) +
            " | shader " + shader.name + " | supported " + shader.isSupported + " | bounds " + renderer.bounds.size);
    }

    private void RefreshImages()
    {
        try
        {
            availableImages = Directory.EnumerateFiles(Path.Combine(pluginDirectory, "Images"))
                .Concat(Directory.EnumerateFiles(pluginDirectory))
                .Where(p => new[] { ".png", ".jpg", ".jpeg" }.Contains(Path.GetExtension(p).ToLowerInvariant()))
                .Select(p => p.Substring(pluginDirectory.Length).TrimStart(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))
                .OrderBy(p => p, StringComparer.OrdinalIgnoreCase).ToArray();
        }
        catch (Exception e)
        {
            availableImages = Array.Empty<string>();
            status = "Could not list images: " + e.Message;
        }
    }

    private void OnGUI()
    {
        if (!selectorOpen) return;
        GUILayout.BeginArea(new Rect(20, 20, 360, 390), GUI.skin.box);
        GUILayout.Label("Happy Fusang - select image");
        GUILayout.Label("Place PNG or JPG files in the Images folder.");
        if (GUILayout.Button("Refresh")) RefreshImages();
        scroll = GUILayout.BeginScrollView(scroll, GUILayout.Height(260));
        foreach (string path in availableImages)
        {
            if (GUILayout.Button(path) && LoadImage(path))
            {
                imagePath.Value = path;
                selectorOpen = false;
            }
        }
        if (availableImages.Length == 0) GUILayout.Label("No images found.");
        GUILayout.EndScrollView();
        GUILayout.Label(status);
        if (GUILayout.Button("Close (F9)")) selectorOpen = false;
        GUILayout.EndArea();
    }

    private void DumpCandidates()
    {
        foreach (var r in FindObjectsOfType<Renderer>(true))
        {
            if (!InScene(r)) continue;
            string path = HierarchyPath(r.transform);
            if (path.IndexOf("STGiantBall", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("WhiteBall", StringComparison.OrdinalIgnoreCase) >= 0)
                Logger.LogInfo(r.gameObject.scene.name + " | " + r.GetType().Name + " | " + path + " | " + r.bounds.size);
        }
    }

    private void Restore()
    {
        foreach (var surface in surfaces)
        {
            if (surface.Renderer != null)
            {
                var current = surface.Renderer.sharedMaterials;
                if (current.SequenceEqual(surface.Replacement))
                    surface.Renderer.sharedMaterials = surface.Original;
                surface.Renderer.SetPropertyBlock(surface.Properties);
            }
            foreach (var material in surface.Replacement)
                if (material != null) Destroy(material);
            if (surface.Projected != null) Destroy(surface.Projected);
        }
        surfaces.Clear();
    }

    private void OnDestroy()
    {
        Restore();
        if (image != null) Destroy(image);
    }
}
