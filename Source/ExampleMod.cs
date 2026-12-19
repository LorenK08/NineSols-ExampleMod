
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.SceneManagement;
using System.Collections.Generic;

[BepInPlugin(
    "com.happyfusang.smiley",
    "Happy Fusang",
    "1.0.0"
)]
public class HappyFusangPlugin : BaseUnityPlugin
{
    private ConfigEntry<string> targetName;
    private ConfigEntry<float> faceScale;

    private Renderer target;
    private GameObject faceRoot;

    private float scanTimer;

    private readonly List<GameObject> faceParts =
        new List<GameObject>();

    private void Awake()
    {
        targetName = Config.Bind(
            "General",
            "TargetName",
            "Fusang",
            "Name fragment used to find the orb."
        );

        faceScale = Config.Bind(
            "General",
            "FaceScale",
            0.85f,
            "Size of the smiley relative to the orb."
        );

        Logger.LogInfo("Happy Fusang loaded!");
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.F8))
            DumpRenderers();

        scanTimer += Time.deltaTime;

        if (target == null && scanTimer > 2f)
        {
            scanTimer = 0f;
            FindOrb();
        }

        if (target != null && faceRoot == null)
            CreateFace();
    }

    private void LateUpdate()
    {
        if (target == null || faceRoot == null)
            return;

        UpdateFacePosition();
    }

    private void FindOrb()
    {
        Renderer[] renderers =
            FindObjectsOfType<Renderer>(true);

        foreach (Renderer r in renderers)
        {
            if (r == null)
                continue;

            if (r.gameObject.name.Contains(
                targetName.Value,
                System.StringComparison.OrdinalIgnoreCase))
            {
                target = r;

                Logger.LogInfo(
                    "Found Fusang target: " + r.name
                );

                return;
            }
        }
    }

    private GameObject MakePart(
        string name,
        Vector3 scale,
        Color color)
    {
        GameObject obj = GameObject.CreatePrimitive(
            PrimitiveType.Sphere
        );

        obj.name = "HappyFusang_" + name;

        Collider col = obj.GetComponent<Collider>();

        if (col != null)
            Destroy(col);

        Renderer renderer = obj.GetComponent<Renderer>();

        Material mat = new Material(
            Shader.Find("Sprites/Default")
        );

        mat.color = color;
        renderer.material = mat;

        obj.transform.SetParent(faceRoot.transform, false);
        obj.transform.localScale = scale;

        faceParts.Add(obj);

        return obj;
    }

    private void CreateFace()
    {
        faceRoot = new GameObject("HappyFusang_Face");

        Color black = Color.black;

        // Eyes
        MakePart(
            "LeftEye",
            Vector3.one * 0.16f,
            black
        );

        MakePart(
            "RightEye",
            Vector3.one * 0.16f,
            black
        );

        // Curved smile, constructed from small spheres
        for (int i = 0; i <= 12; i++)
        {
            float t = i / 12f;

            float x = Mathf.Lerp(-0.38f, 0.38f, t);

            float y = -0.15f -
                0.22f * Mathf.Sin(t * Mathf.PI);

            MakePart(
                "Smile" + i,
                Vector3.one * 0.075f,
                black
            );
        }

        Logger.LogInfo("Created the smiley face!");
    }

    private void UpdateFacePosition()
    {
        Bounds bounds = target.bounds;

        Vector3 center = bounds.center;

        Camera cam = Camera.main;

        if (cam == null)
            return;

        Vector3 direction =
            (cam.transform.position - center).normalized;

        float radius = Mathf.Max(
            bounds.extents.x,
            bounds.extents.y,
            bounds.extents.z
        );

        faceRoot.transform.position =
            center + direction * radius * 1.015f;

        faceRoot.transform.rotation =
            Quaternion.LookRotation(direction);

        float size = radius * faceScale.Value;

        faceRoot.transform.localScale =
            Vector3.one * size;

        // Eyes
        faceParts[0].transform.localPosition =
            new Vector3(-0.23f, 0.18f, 0f);

        faceParts[1].transform.localPosition =
            new Vector3(0.23f, 0.18f, 0f);

        // Smile
        for (int i = 0; i <= 12; i++)
        {
            float t = i / 12f;

            float x = Mathf.Lerp(-0.38f, 0.38f, t);

            float y = -0.15f -
                0.22f * Mathf.Sin(t * Mathf.PI);

            faceParts[i + 2].transform.localPosition =
                new Vector3(x, y, 0f);
        }
    }

    private void DumpRenderers()
    {
        Renderer[] renderers =
            FindObjectsOfType<Renderer>(true);

        Logger.LogInfo("=== SCENE RENDERERS ===");

        foreach (Renderer r in renderers)
        {
            if (r == null)
                continue;

            Logger.LogInfo(
                r.name +
                " | Position: " + r.bounds.center +
                " | Size: " + r.bounds.size
            );
        }

        Logger.LogInfo("=== END RENDERERS ===");
    }

    private void OnDestroy()
    {
        if (faceRoot != null)
            Destroy(faceRoot);
    }
}
