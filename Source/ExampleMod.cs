using System;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;

[BepInPlugin("com.happyfusang.smiley", "Happy Fusang", "1.2.0")]
public class HappyFusangPlugin : BaseUnityPlugin
{
    private ConfigEntry<string> imagePath = null!;
    private ConfigEntry<string> sceneName = null!;
    private ConfigEntry<string> targetPath = null!;
    private string pluginDirectory = "";
    private Texture2D? image;
    private MeshRenderer? target;
    private Material[]? originalMaterials;
    private Material[]? replacementMaterials;
    private float scanTimer;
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
        targetPath = Config.Bind("Target", "HierarchySuffix", "STGiantBall/Ball/Mesh_WhiteBall",
            "Hierarchy suffix of the white ball mesh found in the arena assets.");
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
            if (replacementMaterials != null)
                foreach (var material in replacementMaterials)
                    if (material != null) material.mainTexture = next;
            var previous = image;
            image = next;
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

        if (target != null && InScene(target)) return;
        if (target != null || replacementMaterials != null) Restore();
        if (image == null) return;
        scanTimer += Time.unscaledDeltaTime;
        if (scanTimer < 2f) return;
        scanTimer = 0f;
        if (string.IsNullOrWhiteSpace(targetPath.Value)) return;
        foreach (var renderer in FindObjectsOfType<MeshRenderer>(true))
        {
            if (!InScene(renderer)) continue;
            string path = HierarchyPath(renderer.transform);
            if (path.EndsWith("/" + targetPath.Value, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(path, targetPath.Value, StringComparison.OrdinalIgnoreCase))
            {
                Apply(renderer);
                if (target != null) return;
            }
        }
    }

    private void Apply(MeshRenderer renderer)
    {
        if (image == null) return;
        Shader shader = Shader.Find("Unlit/Transparent");
        if (shader == null) shader = Shader.Find("Unlit/Texture");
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
            if (originals[i] != null)
                material.renderQueue = originals[i].renderQueue;
            replacements[i] = material;
        }
        originalMaterials = originals;
        replacementMaterials = replacements;
        target = renderer;
        renderer.sharedMaterials = replacements;
        Logger.LogInfo("Wrapped image onto: " + HierarchyPath(renderer.transform));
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
        foreach (var r in FindObjectsOfType<MeshRenderer>(true))
        {
            if (!InScene(r)) continue;
            string path = HierarchyPath(r.transform);
            if (path.IndexOf("STGiantBall", StringComparison.OrdinalIgnoreCase) >= 0 ||
                path.IndexOf("WhiteBall", StringComparison.OrdinalIgnoreCase) >= 0)
                Logger.LogInfo(r.gameObject.scene.name + " | " + path + " | " + r.bounds.size);
        }
    }

    private void Restore()
    {
        if (target != null && originalMaterials != null && replacementMaterials != null)
        {
            var current = target.sharedMaterials;
            if (current.SequenceEqual(replacementMaterials))
                target.sharedMaterials = originalMaterials;
        }
        if (replacementMaterials != null)
            foreach (var material in replacementMaterials)
                if (material != null) Destroy(material);
        target = null;
        originalMaterials = null;
        replacementMaterials = null;
    }

    private void OnDestroy()
    {
        Restore();
        if (image != null) Destroy(image);
    }
}
