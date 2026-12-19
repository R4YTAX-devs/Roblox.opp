using System.Collections.Generic;
using UnityEngine;

public class TreeObj : MonoBehaviour
{
    public int hp = 3;
    public bool falling;
    float shake, t;
    Quaternion q0, q1;

    public bool Hit(Vector3 from)
    {
        if (falling) return false;
        hp--;
        shake = 0.3f;
        if (hp <= 0)
        {
            falling = true;
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
            Vector3 d = transform.position - from;
            d.y = 0;
            d.Normalize();
            q0 = transform.rotation;
            q1 = Quaternion.AngleAxis(88f, Vector3.Cross(Vector3.up, d)) * q0;
            Destroy(gameObject, 6f);
            return true;
        }
        return false;
    }

    void Update()
    {
        if (falling)
        {
            t += Time.deltaTime / 1.6f;
            float k = Mathf.Clamp01(t);
            transform.rotation = Quaternion.Slerp(q0, q1, k * k);
        }
        else if (shake > 0)
        {
            shake -= Time.deltaTime;
            if (shake <= 0) transform.rotation = Quaternion.identity;
            else transform.rotation = Quaternion.Euler(Mathf.Sin(Time.time * 55f) * shake * 8f, 0, Mathf.Cos(Time.time * 49f) * shake * 8f);
        }
    }
}

public class Game : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot() { new GameObject("Game").AddComponent<Game>(); }

    class Btn
    {
        public string id;
        public Rect r;
        public bool held, down, was;
        public int fid = -1;
    }

    List<Btn> btns = new List<Btn>();
    Btn bAct, bUse, bReload, bSwap, bTorch;

    Transform cam, ptf;
    CharacterController cc;
    Transform axeM, gunM, torchM;
    Light torchLight, muzzle, fireLight;
    ParticleSystem torchFlame, fireFlame, snow;
    GameObject stackedLogs;
    AudioSource sfx, sfxLow, windSrc;
    AudioClip clipShot, clipChop, clipStep, clipWind;
    Material matAdd, matSprite;
    Texture2D circ, soft;
    Vector3 firePos = new Vector3(-2.5f, 0f, -1.5f);

    readonly Vector3 axeBase = new Vector3(0.38f, -0.46f, 0.6f);
    readonly Vector3 gunBase = new Vector3(0.28f, -0.27f, 0.55f);
    readonly Vector3 torchBase = new Vector3(-0.4f, -0.4f, 0.55f);

    float yaw = 270f, pitch, vy, stepT, actCool, swing, recoil, reload, muzzleT, msgT, fireLevel;
    bool chopDone, lit, torchOn = true, wasInside, nearFire;
    int tool, wood, mag = 8, reserve = 24;
    const int NEED = 6, MAGSIZE = 8;
    string msg = "";
    int stickId = -1, lookId = -1;
    Vector2 stickOrigin, stickVec, lookDelta;
    GUIStyle sLabel, sBtn;

    // ------------------------------------------------------------ setup
    void Awake()
    {
        Application.targetFrameRate = 60;
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
        Screen.orientation = ScreenOrientation.LandscapeLeft;
        QualitySettings.pixelLightCount = 4;
        QualitySettings.shadows = ShadowQuality.HardOnly;
        QualitySettings.shadowDistance = 35f;

        Color fogCol = new Color(0.11f, 0.13f, 0.17f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = fogCol;
        RenderSettings.fogDensity = 0.011f;
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.1f, 0.115f, 0.15f);
        RenderSettings.skybox = null;

        MakeTextures();
        BuildWorld();
        BuildPlayer();
        BuildAudio();
        BuildSnow();
        Show("Your fire is almost out. Find wood.");
    }

    void MakeTextures()
    {
        int n = 64;
        circ = new Texture2D(n, n, TextureFormat.RGBA32, false);
        soft = new Texture2D(n, n, TextureFormat.RGBA32, false);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = (x - n / 2f) / (n / 2f), dy = (y - n / 2f) / (n / 2f);
                float d = Mathf.Sqrt(dx * dx + dy * dy);
                circ.SetPixel(x, y, new Color(1, 1, 1, d < 1f ? (d > 0.9f ? 1f : 0.55f) : 0f));
                float a = Mathf.Clamp01(1f - d);
                soft.SetPixel(x, y, new Color(1, 1, 1, a * a));
            }
        circ.Apply();
        soft.Apply();
        matAdd = new Material(Shader.Find("Legacy Shaders/Particles/Additive"));
        matAdd.mainTexture = soft;
        matSprite = new Material(Shader.Find("Sprites/Default"));
        matSprite.mainTexture = soft;
    }

    Texture2D Tex(Color a, Color b, float fx, float fy)
    {
        int n = 128;
        var t = new Texture2D(n, n, TextureFormat.RGBA32, true);
        var px = new Color[n * n];
        float ox = Random.value * 100f, oy = Random.value * 100f;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float v = Mathf.PerlinNoise(ox + x / (float)n * fx, oy + y / (float)n * fy);
                float v2 = Mathf.PerlinNoise(ox + x / (float)n * fx * 3.1f, oy + y / (float)n * fy * 3.1f);
                float k = Mathf.Clamp01(((v * 0.65f + v2 * 0.35f) - 0.25f) * 1.8f);
                px[y * n + x] = Color.Lerp(a, b, k);
            }
        t.SetPixels(px);
        t.wrapMode = TextureWrapMode.Repeat;
        t.Apply(true);
        return t;
    }

    Material M(Texture2D t, float tile, float gloss)
    {
        var m = new Material(Shader.Find("Standard"));
        m.mainTexture = t;
        m.mainTextureScale = new Vector2(tile, tile);
        m.SetFloat("_Glossiness", gloss);
        m.enableInstancing = true;
        return m;
    }

    GameObject Prim(PrimitiveType t, Vector3 pos, Vector3 scale, Material m, Transform parent = null, bool col = true)
    {
        var g = GameObject.CreatePrimitive(t);
        if (parent != null) g.transform.SetParent(parent, false);
        g.transform.localPosition = pos;
        g.transform.localScale = scale;
        g.GetComponent<Renderer>().sharedMaterial = m;
        if (!col) Destroy(g.GetComponent<Collider>());
        return g;
    }

    Mesh MakeCrown()
    {
        var verts = new List<Vector3>();
        var tris = new List<int>();
        float[,] cones = { { 2.3f, 3.2f, 1.6f }, { 1.8f, 2.8f, 3.3f }, { 1.2f, 2.4f, 4.9f } };
        int seg = 10;
        for (int c = 0; c < 3; c++)
        {
            float r = cones[c, 0], h = cones[c, 1], y0 = cones[c, 2];
            int b = verts.Count;
            for (int i = 0; i < seg; i++)
            {
                float a = i / (float)seg * Mathf.PI * 2f;
                verts.Add(new Vector3(Mathf.Cos(a) * r, y0, Mathf.Sin(a) * r));
            }
            verts.Add(new Vector3(0, y0 + h, 0));
            for (int i = 0; i < seg; i++)
            {
                tris.Add(b + i);
                tris.Add(b + seg);
                tris.Add(b + (i + 1) % seg);
            }
        }
        var m = new Mesh();
        m.SetVertices(verts);
        m.SetTriangles(tris, 0);
        var uv = new Vector2[verts.Count];
        for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(verts[i].x * 0.3f, verts[i].y * 0.3f);
        m.uv = uv;
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    void BuildWorld()
    {
        Random.InitState(7);
        var snowM = M(Tex(new Color(0.78f, 0.82f, 0.89f), new Color(0.95f, 0.97f, 1f), 7, 7), 220, 0.15f);
        var woodM = M(Tex(new Color(0.2f, 0.13f, 0.08f), new Color(0.36f, 0.25f, 0.14f), 2, 30), 2, 0.05f);
        var floorM = M(Tex(new Color(0.16f, 0.11f, 0.07f), new Color(0.3f, 0.2f, 0.12f), 2, 24), 3, 0.1f);
        var roofM = M(Tex(new Color(0.12f, 0.09f, 0.07f), new Color(0.2f, 0.14f, 0.1f), 4, 20), 3, 0.05f);
        var roofSnowM = M(Tex(new Color(0.8f, 0.84f, 0.9f), new Color(0.95f, 0.97f, 1f), 6, 6), 6, 0.1f);
        var stoneM = M(Tex(new Color(0.22f, 0.22f, 0.24f), new Color(0.42f, 0.42f, 0.45f), 8, 8), 1, 0.1f);
        var rockM = M(Tex(new Color(0.16f, 0.17f, 0.19f), new Color(0.33f, 0.34f, 0.38f), 5, 5), 1, 0.1f);
        var mountM = M(Tex(new Color(0.14f, 0.16f, 0.21f), new Color(0.3f, 0.33f, 0.4f), 3, 3), 3, 0f);
        var barkM = M(Tex(new Color(0.15f, 0.1f, 0.07f), new Color(0.3f, 0.21f, 0.13f), 6, 0.6f), 1, 0.05f);
        var needleM = M(Tex(new Color(0.04f, 0.1f, 0.07f), new Color(0.12f, 0.22f, 0.14f), 14, 14), 1, 0.05f);
        var clothM = M(Tex(new Color(0.25f, 0.07f, 0.07f), new Color(0.4f, 0.12f, 0.1f), 10, 10), 1, 0f);
        var metalM = M(Tex(new Color(0.1f, 0.1f, 0.11f), new Color(0.2f, 0.2f, 0.22f), 6, 6), 1, 0.6f);

        // ground
        Prim(PrimitiveType.Cube, new Vector3(0, -0.5f, 0), new Vector3(700, 1, 700), snowM);

        // moonlight
        var lg = new GameObject("Moon");
        var moon = lg.AddComponent<Light>();
        moon.type = LightType.Directional;
        moon.color = new Color(0.6f, 0.68f, 0.9f);
        moon.intensity = 0.65f;
        moon.shadows = LightShadows.Hard;
        lg.transform.rotation = Quaternion.Euler(42f, -30f, 0);

        // mountains
        for (int i = 0; i < 14; i++)
        {
            float a = i / 14f * Mathf.PI * 2f + Random.value * 0.3f;
            float d = 115f + Random.value * 40f;
            var sc = new Vector3(110f + Random.value * 70f, 55f + Random.value * 40f, 110f + Random.value * 70f);
            Prim(PrimitiveType.Sphere, new Vector3(Mathf.Cos(a) * d, -sc.y * 0.12f, Mathf.Sin(a) * d), sc, mountM, null, false);
        }

        BuildCabin(woodM, floorM, roofM, roofSnowM, clothM, stoneM, barkM);
        BuildFire(stoneM, barkM);

        // rocks
        for (int i = 0; i < 40; i++)
        {
            float a = Random.value * Mathf.PI * 2f, d = 9f + Random.value * 65f;
            float s = 0.6f + Random.value * 1.8f;
            var g = Prim(PrimitiveType.Sphere, new Vector3(Mathf.Cos(a) * d, s * 0.2f, Mathf.Sin(a) * d), new Vector3(s * 1.3f, s * 0.8f, s), rockM);
            g.transform.rotation = Quaternion.Euler(Random.value * 20f, Random.value * 360f, Random.value * 20f);
        }

        // broken planks / debris near the cabin
        for (int i = 0; i < 28; i++)
        {
            float a = Random.value * Mathf.PI * 2f, d = 5.5f + Random.value * 9f;
            var g = Prim(PrimitiveType.Cube, new Vector3(Mathf.Cos(a) * d, 0.08f, Mathf.Sin(a) * d), new Vector3(0.12f, 0.04f, 0.9f + Random.value * 1.2f), woodM, null, false);
            g.transform.rotation = Quaternion.Euler(Random.value * 25f, Random.value * 360f, Random.value * 25f);
        }

        // crooked fence
        for (int i = 0; i < 10; i++)
        {
            float x = -15f + i * 2.3f;
            var p = Prim(PrimitiveType.Cube, new Vector3(x, 0.65f, 11f), new Vector3(0.14f, 1.4f, 0.14f), woodM);
            p.transform.rotation = Quaternion.Euler(0, 0, (Random.value - 0.5f) * 26f);
            if (i % 3 != 2)
            {
                var r = Prim(PrimitiveType.Cube, new Vector3(x + 1.15f, 0.9f, 11f), new Vector3(2.3f, 0.12f, 0.05f), woodM, null, false);
                r.transform.rotation = Quaternion.Euler(0, 0, (Random.value - 0.5f) * 18f);
            }
        }

        // barrel
        Prim(PrimitiveType.Cylinder, new Vector3(6.2f, 0.55f, 4.6f), new Vector3(0.8f, 0.55f, 0.8f), woodM);
        Prim(PrimitiveType.Cylinder, new Vector3(6.2f, 0.56f, 4.6f), new Vector3(0.84f, 0.06f, 0.84f), metalM, null, false);

        // trees
        var crown = MakeCrown();
        for (int i = 0; i < 110; i++)
        {
            float a = Random.value * Mathf.PI * 2f;
            float d = i < 14 ? 12f + Random.value * 10f : 14f + Random.value * 58f;
            float x = Mathf.Cos(a) * d, z = Mathf.Sin(a) * d;
            if (Mathf.Abs(x) < 8f && Mathf.Abs(z) < 7f) continue;
            if (Mathf.Abs(z - 11f) < 1.2f && x > -16f && x < 8f) continue;
            float s = 0.8f + Random.value * 0.8f;
            var root = new GameObject("Tree");
            root.transform.position = new Vector3(x, 0, z);
            root.transform.localScale = Vector3.one * s;
            root.AddComponent<TreeObj>();
            Prim(PrimitiveType.Cylinder, new Vector3(0, 3f, 0), new Vector3(0.38f, 3f, 0.38f), barkM, root.transform);
            var cr = new GameObject("Crown");
            cr.transform.SetParent(root.transform, false);
            cr.AddComponent<MeshFilter>().sharedMesh = crown;
            var mr = cr.AddComponent<MeshRenderer>();
            mr.sharedMaterial = needleM;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    void BuildCabin(Material wood, Material floorM, Material roof, Material roofSnow, Material cloth, Material stone, Material bark)
    {
        var root = new GameObject("Cabin").transform;
        float H = 3f, T = 0.3f;
        Prim(PrimitiveType.Cube, new Vector3(0, 0.05f, 0), new Vector3(8.4f, 0.1f, 6.4f), floorM, root);
        Prim(PrimitiveType.Cube, new Vector3(0, H / 2, -3.15f), new Vector3(8.6f, H, T), wood, root);
        Prim(PrimitiveType.Cube, new Vector3(-4.15f, H / 2, 0), new Vector3(T, H, 6.6f), wood, root);
        Prim(PrimitiveType.Cube, new Vector3(4.15f, H / 2, 0), new Vector3(T, H, 6.6f), wood, root);
        Prim(PrimitiveType.Cube, new Vector3(-2.65f, H / 2, 3.15f), new Vector3(3.3f, H, T), wood, root);
        Prim(PrimitiveType.Cube, new Vector3(2.65f, H / 2, 3.15f), new Vector3(3.3f, H, T), wood, root);
        Prim(PrimitiveType.Cube, new Vector3(0, 2.5f, 3.15f), new Vector3(2f, 1f, T), wood, root);
        Prim(PrimitiveType.Cube, new Vector3(0, 3.12f, 0), new Vector3(9.4f, 0.25f, 7.4f), roof, root);
        Prim(PrimitiveType.Cube, new Vector3(0, 3.35f, 0), new Vector3(9.5f, 0.22f, 7.5f), roofSnow, root);

        // furniture
        Prim(PrimitiveType.Cube, new Vector3(3.0f, 0.4f, -2.0f), new Vector3(1.6f, 0.6f, 2.4f), cloth, root);
        Prim(PrimitiveType.Cube, new Vector3(0.3f, 0.5f, -2.3f), new Vector3(1.6f, 0.1f, 0.9f), bark, root);
        Prim(PrimitiveType.Cube, new Vector3(-0.4f, 0.25f, -2.3f), new Vector3(0.1f, 0.5f, 0.8f), bark, root);
        Prim(PrimitiveType.Cube, new Vector3(1.0f, 0.25f, -2.3f), new Vector3(0.1f, 0.5f, 0.8f), bark, root);
        Prim(PrimitiveType.Cube, new Vector3(-3.4f, 0.4f, 2.0f), new Vector3(0.8f, 0.8f, 0.8f), wood, root);
        Prim(PrimitiveType.Cube, new Vector3(-3.6f, 1.5f, -2.9f), new Vector3(0.7f, 0.08f, 0.3f), bark, root);
        Prim(PrimitiveType.Cube, new Vector3(-3.4f, 0.9f, 0.8f), new Vector3(0.8f, 0.5f, 0.7f), stone, root);
    }

    ParticleSystem MakeFlame(Transform parent, Vector3 pos, float size, float rate)
    {
        var go = new GameObject("Flame");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(-90, 0, 0);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop();
        var main = ps.main;
        main.loop = true;
        main.startLifetime = 0.8f;
        main.startSpeed = 0.5f * size;
        main.startSize = new ParticleSystem.MinMaxCurve(0.25f * size, 0.55f * size);
        main.startColor = new Color(1f, 0.6f, 0.15f, 0.9f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.gravityModifier = -0.15f;
        main.maxParticles = 200;
        var em = ps.emission;
        em.rateOverTime = rate;
        var sh = ps.shape;
        sh.shapeType = ParticleSystemShapeType.Cone;
        sh.angle = 9f;
        sh.radius = 0.12f * size;
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.9f, 0.5f), 0f), new GradientColorKey(new Color(1f, 0.4f, 0.05f), 0.5f), new GradientColorKey(new Color(0.3f, 0.05f, 0f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, 0.15f), new GradientAlphaKey(0f, 1f) });
        col.color = g;
        var szl = ps.sizeOverLifetime;
        szl.enabled = true;
        szl.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0, 1f), new Keyframe(1, 0.1f)));
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = matAdd;
        ps.Play();
        return ps;
    }

    void BuildFire(Material stone, Material bark)
    {
        var f = new GameObject("Campfire").transform;
        f.position = firePos;
        for (int i = 0; i < 9; i++)
        {
            float a = i / 9f * Mathf.PI * 2f;
            var s = Prim(PrimitiveType.Cube, new Vector3(Mathf.Cos(a) * 0.65f, 0.1f, Mathf.Sin(a) * 0.65f), new Vector3(0.24f, 0.2f, 0.3f), stone, f, false);
            s.transform.localRotation = Quaternion.Euler(0, -a * Mathf.Rad2Deg, 0);
        }
        for (int i = 0; i < 3; i++)
        {
            var l = Prim(PrimitiveType.Cylinder, new Vector3(0, 0.14f, 0), new Vector3(0.1f, 0.4f, 0.1f), bark, f, false);
            l.transform.localRotation = Quaternion.Euler(0, i * 60f, 90f);
        }
        stackedLogs = new GameObject("Stack");
        stackedLogs.transform.SetParent(f, false);
        for (int i = 0; i < 6; i++)
        {
            var l = Prim(PrimitiveType.Cylinder, new Vector3(0, 0.3f + (i % 2) * 0.12f, 0), new Vector3(0.11f, 0.45f, 0.11f), bark, stackedLogs.transform, false);
            l.transform.localRotation = Quaternion.Euler(0, i * 40f, 90f);
        }
        stackedLogs.SetActive(false);
        fireFlame = MakeFlame(f, new Vector3(0, 0.25f, 0), 2.2f, 40f);
        var em = fireFlame.emission;
        em.enabled = false;
        var lgo = new GameObject("FireLight");
        lgo.transform.SetParent(f, false);
        lgo.transform.localPosition = new Vector3(0, 0.7f, 0);
        fireLight = lgo.AddComponent<Light>();
        fireLight.type = LightType.Point;
        fireLight.shadows = LightShadows.None;
        fireLight.color = new Color(1f, 0.25f, 0.08f);
        fireLight.range = 3.5f;
        fireLight.intensity = 0.5f;
    }

    void BuildPlayer()
    {
        var p = new GameObject("Player");
        p.transform.position = new Vector3(1.2f, 0.1f, -0.8f);
        ptf = p.transform;
        cc = p.AddComponent<CharacterController>();
        cc.height = 1.8f;
        cc.radius = 0.32f;
        cc.center = new Vector3(0, 0.9f, 0);
        cc.stepOffset = 0.3f;
        cc.skinWidth = 0.05f;

        var cg = new GameObject("Cam");
        cg.tag = "MainCamera";
        cg.transform.SetParent(ptf, false);
        cg.transform.localPosition = new Vector3(0, 1.6f, 0);
        var c = cg.AddComponent<Camera>();
        c.fieldOfView = 68f;
        c.nearClipPlane = 0.04f;
        c.farClipPlane = 400f;
        c.clearFlags = CameraClearFlags.SolidColor;
        c.backgroundColor = RenderSettings.fogColor;
        cg.AddComponent<AudioListener>();
        cam = cg.transform;

        var metal = M(Tex(new Color(0.08f, 0.08f, 0.09f), new Color(0.2f, 0.2f, 0.22f), 6, 6), 1, 0.5f);
        var handle = M(Tex(new Color(0.18f, 0.11f, 0.06f), new Color(0.32f, 0.2f, 0.1f), 2, 20), 1, 0.1f);

        // axe
        axeM = new GameObject("Axe").transform;
        axeM.SetParent(cam, false);
        axeM.localPosition = axeBase;
        Prim(PrimitiveType.Cylinder, new Vector3(0, 0.3f, 0), new Vector3(0.035f, 0.32f, 0.035f), handle, axeM, false);
        Prim(PrimitiveType.Cube, new Vector3(0, 0.56f, 0.08f), new Vector3(0.03f, 0.14f, 0.22f), metal, axeM, false);

        // gun
        gunM = new GameObject("Gun").transform;
        gunM.SetParent(cam, false);
        gunM.localPosition = gunBase;
        Prim(PrimitiveType.Cube, new Vector3(0, 0, 0.12f), new Vector3(0.06f, 0.09f, 0.34f), metal, gunM, false);
        var barrel = Prim(PrimitiveType.Cylinder, new Vector3(0, 0.03f, 0.4f), new Vector3(0.025f, 0.2f, 0.025f), metal, gunM, false);
        barrel.transform.localRotation = Quaternion.Euler(90, 0, 0);
        var grip = Prim(PrimitiveType.Cube, new Vector3(0, -0.1f, 0.02f), new Vector3(0.05f, 0.14f, 0.07f), handle, gunM, false);
        grip.transform.localRotation = Quaternion.Euler(15, 0, 0);
        var mg = new GameObject("Muzzle");
        mg.transform.SetParent(gunM, false);
        mg.transform.localPosition = new Vector3(0, 0.03f, 0.65f);
        muzzle = mg.AddComponent<Light>();
        muzzle.type = LightType.Point;
        muzzle.color = new Color(1f, 0.8f, 0.5f);
        muzzle.range = 14f;
        muzzle.intensity = 4f;
        muzzle.shadows = LightShadows.None;
        muzzle.enabled = false;
        gunM.gameObject.SetActive(false);

        // torch (left hand)
        torchM = new GameObject("Torch").transform;
        torchM.SetParent(cam, false);
        torchM.localPosition = torchBase;
        torchM.localRotation = Quaternion.Euler(12, 8, 0);
        Prim(PrimitiveType.Cylinder, new Vector3(0, 0.25f, 0), new Vector3(0.045f, 0.27f, 0.045f), handle, torchM, false);
        torchFlame = MakeFlame(torchM, new Vector3(0, 0.55f, 0), 0.9f, 35f);
        var tl = new GameObject("TorchLight");
        tl.transform.SetParent(torchM, false);
        tl.transform.localPosition = new Vector3(0, 0.7f, 0.1f);
        torchLight = tl.AddComponent<Light>();
        torchLight.type = LightType.Point;
        torchLight.color = new Color(1f, 0.68f, 0.38f);
        torchLight.range = 15f;
        torchLight.intensity = 2.3f;
        torchLight.shadows = LightShadows.None;

        Layout();
    }

    void BuildSnow()
    {
        var go = new GameObject("Snow");
        go.transform.rotation = Quaternion.identity;
        snow = go.AddComponent<ParticleSystem>();
        snow.Stop();
        var main = snow.main;
        main.loop = true;
        main.startLifetime = 5f;
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
        main.startColor = new Color(1f, 1f, 1f, 0.75f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 3000;
        var em = snow.emission;
        em.rateOverTime = 800f;
        var sh = snow.shape;
        sh.shapeType = ParticleSystemShapeType.Box;
        sh.scale = new Vector3(40f, 1f, 40f);
        var vel = snow.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.World;
        vel.x = 1.3f;
        vel.y = -2.8f;
        vel.z = 0.4f;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = matSprite;
        snow.Play();
    }

    // ------------------------------------------------------------ audio
    AudioClip MakeClip(string n, float sec, System.Func<float, float> gen)
    {
        int len = (int)(44100 * sec);
        var d = new float[len];
        for (int i = 0; i < len; i++) d[i] = gen(i / 44100f);
        var c = AudioClip.Create(n, len, 1, 44100, false);
        c.SetData(d, 0);
        return c;
    }

    void BuildAudio()
    {
        sfx = gameObject.AddComponent<AudioSource>();
        sfxLow = gameObject.AddComponent<AudioSource>();
        sfxLow.pitch = 0.5f;
        windSrc = gameObject.AddComponent<AudioSource>();

        float a = 0, b = 0;
        clipWind = MakeClip("wind", 6f, t =>
        {
            float w = Random.value * 2f - 1f;
            a += (w - a) * 0.03f;
            b += (a - b) * 0.06f;
            return Mathf.Clamp(b * 14f * (0.6f + 0.4f * Mathf.Sin(t * Mathf.PI * 2f / 3f)), -1f, 1f);
        });
        float c = 0;
        clipShot = MakeClip("shot", 0.6f, t =>
        {
            float w = Random.value * 2f - 1f;
            c += (w - c) * 0.35f;
            float v = (c * 1.4f + Mathf.Sin(t * Mathf.PI * 2f * 60f) * 0.8f * Mathf.Exp(-t * 18f)) * Mathf.Exp(-t * 10f) * 1.6f;
            return Mathf.Clamp(v, -1f, 1f);
        });
        clipChop = MakeClip("chop", 0.25f, t =>
        {
            float w = Random.value * 2f - 1f;
            return Mathf.Clamp(Mathf.Sin(t * Mathf.PI * 2f * 95f) * Mathf.Exp(-t * 24f) * 0.9f + w * Mathf.Exp(-t * 70f) * 0.5f, -1f, 1f);
        });
        float s = 0;
        clipStep = MakeClip("step", 0.12f, t =>
        {
            float w = Random.value * 2f - 1f;
            s += (w - s) * 0.25f;
            return Mathf.Clamp(s * Mathf.Exp(-t * 28f) * 2.2f, -1f, 1f);
        });
        windSrc.clip = clipWind;
        windSrc.loop = true;
        windSrc.volume = 0.55f;
        windSrc.Play();
    }

    // ------------------------------------------------------------ input
    Rect Circ(float cx, float cy, float r) { return new Rect(cx - r, cy - r, r * 2f, r * 2f); }

    void Layout()
    {
        float s = Screen.height / 720f, W = Screen.width, H = Screen.height;
        if (btns.Count == 0)
        {
            bAct = new Btn { id = "ACT" };
            bUse = new Btn { id = "USE" };
            bReload = new Btn { id = "RELOAD" };
            bSwap = new Btn { id = "SWAP" };
            bTorch = new Btn { id = "TORCH" };
            btns.AddRange(new[] { bAct, bUse, bReload, bSwap, bTorch });
        }
        bAct.r = Circ(W - 150 * s, H - 150 * s, 85 * s);
        bUse.r = Circ(W - 335 * s, H - 105 * s, 55 * s);
        bReload.r = Circ(W - 100 * s, H - 330 * s, 50 * s);
        bSwap.r = Circ(W - 265 * s, H - 265 * s, 50 * s);
        bTorch.r = Circ(W - 440 * s, H - 105 * s, 48 * s);
    }

    void ReadTouches()
    {
        Layout();
        float s = Screen.height / 720f;
        foreach (var b in btns) { b.was = b.held; b.held = false; }
        lookDelta = Vector2.zero;
        bool stickAlive = false, lookAlive = false;
        foreach (var t in Input.touches)
        {
            Vector2 gp = new Vector2(t.position.x, Screen.height - t.position.y);
            if (t.phase == TouchPhase.Began)
            {
                bool on = false;
                foreach (var b in btns) if (b.r.Contains(gp)) { b.fid = t.fingerId; on = true; }
                if (!on)
                {
                    if (gp.x < Screen.width * 0.42f && stickId < 0) { stickId = t.fingerId; stickOrigin = gp; }
                    else if (lookId < 0) lookId = t.fingerId;
                }
            }
            bool ended = t.phase == TouchPhase.Ended || t.phase == TouchPhase.Canceled;
            foreach (var b in btns)
                if (b.fid == t.fingerId) { if (ended) b.fid = -1; else b.held = true; }
            if (t.fingerId == stickId)
            {
                if (ended) stickId = -1;
                else
                {
                    stickAlive = true;
                    Vector2 v = Vector2.ClampMagnitude((gp - stickOrigin) / (100f * s), 1f);
                    stickVec = new Vector2(v.x, -v.y);
                }
            }
            if (t.fingerId == lookId)
            {
                if (ended) lookId = -1;
                else { lookAlive = true; lookDelta += t.deltaPosition; }
            }
        }
        if (!stickAlive) { stickId = -1; stickVec = Vector2.zero; }
        if (!lookAlive) lookId = -1;
        foreach (var b in btns) b.down = b.held && !b.was;
    }

    // ------------------------------------------------------------ gameplay
    void Show(string s) { msg = s; msgT = 3f; }

    void Flash(Vector3 pos, Color c, float t, float range)
    {
        var g = new GameObject("Flash");
        g.transform.position = pos;
        var l = g.AddComponent<Light>();
        l.color = c;
        l.range = range;
        l.intensity = 3f;
        Destroy(g, t);
    }

    void Shoot()
    {
        if (mag <= 0) { Show("Empty - press RELOAD"); actCool = 0.35f; return; }
        mag--;
        actCool = 0.3f;
        recoil = 1f;
        muzzleT = 0.05f;
        sfx.PlayOneShot(clipShot, 1f);
        RaycastHit h;
        if (Physics.Raycast(cam.position, cam.forward, out h, 120f, ~0, QueryTriggerInteraction.Ignore))
            Flash(h.point + h.normal * 0.15f, new Color(1f, 0.8f, 0.5f), 0.06f, 3f);
    }

    void DoChop()
    {
        RaycastHit h;
        if (Physics.Raycast(cam.position, cam.forward, out h, 3.2f, ~0, QueryTriggerInteraction.Ignore))
        {
            sfx.PlayOneShot(clipChop, 0.9f);
            var tr = h.collider.GetComponentInParent<TreeObj>();
            if (tr != null)
            {
                if (tr.Hit(cam.position)) { wood += 2; Show("Tree down!  +2 wood"); }
            }
        }
    }

    void Update()
    {
        float dt = Time.deltaTime;
        ReadTouches();

        // look + move
        yaw += lookDelta.x * 0.13f;
        pitch = Mathf.Clamp(pitch - lookDelta.y * 0.13f, -80f, 80f);
        float spd = stickVec.magnitude > 0.9f ? 4.6f : 2.8f;
        Vector3 mv = (ptf.right * stickVec.x + ptf.forward * stickVec.y) * spd;
        if (cc.isGrounded && vy < 0) vy = -1f;
        vy -= 9.8f * dt;
        mv.y = vy;
        cc.Move(mv * dt);
        ptf.rotation = Quaternion.Euler(0, yaw, 0);
        cam.localRotation = Quaternion.Euler(pitch, 0, 0);

        if (cc.isGrounded && stickVec.magnitude > 0.2f)
        {
            stepT += stickVec.magnitude * spd * dt;
            if (stepT > 2.1f) { stepT = 0; sfx.PlayOneShot(clipStep, 0.35f); }
        }

        // tools
        actCool -= dt;
        if (bSwap.down && reload <= 0 && swing <= 0)
        {
            tool = 1 - tool;
            axeM.gameObject.SetActive(tool == 0);
            gunM.gameObject.SetActive(tool == 1);
        }
        if (bTorch.down)
        {
            torchOn = !torchOn;
            torchLight.enabled = torchOn;
            var e = torchFlame.emission;
            e.enabled = torchOn;
        }
        if (bReload.down && tool == 1 && reload <= 0 && mag < MAGSIZE && reserve > 0) reload = 1.3f;
        if (reload > 0)
        {
            reload -= dt;
            if (reload <= 0)
            {
                int n = Mathf.Min(MAGSIZE - mag, reserve);
                mag += n;
                reserve -= n;
                Show("Reloaded");
            }
        }
        if (bAct.held && actCool <= 0 && reload <= 0)
        {
            if (tool == 0 && swing <= 0) { swing = 0.5f; chopDone = false; actCool = 0.55f; }
            else if (tool == 1) Shoot();
        }
        if (swing > 0)
        {
            swing -= dt;
            float p = 1f - Mathf.Max(swing, 0f) / 0.5f;
            if (p > 0.45f && !chopDone) { chopDone = true; DoChop(); }
        }

        // campfire
        float fd = Vector2.Distance(new Vector2(ptf.position.x, ptf.position.z), new Vector2(firePos.x, firePos.z));
        nearFire = fd < 2.8f;
        if (bUse.down && nearFire && !lit)
        {
            if (wood >= NEED)
            {
                lit = true;
                wood -= NEED;
                stackedLogs.SetActive(true);
                var em = fireFlame.emission;
                em.enabled = true;
                sfxLow.PlayOneShot(clipShot, 0.7f);
                Show("The fire roars back to life.");
            }
            else Show("Not enough wood (" + wood + "/" + NEED + ")");
        }
        fireLevel = Mathf.MoveTowards(fireLevel, lit ? 1f : 0f, dt * 0.5f);
        float fl = 1f + (Mathf.PerlinNoise(Time.time * 8f, 3f) - 0.5f) * 0.6f;
        fireLight.color = Color.Lerp(new Color(1f, 0.25f, 0.08f), new Color(1f, 0.62f, 0.28f), fireLevel);
        fireLight.range = Mathf.Lerp(3.5f, 13f, fireLevel);
        fireLight.intensity = Mathf.Lerp(0.5f, 2.8f, fireLevel) * fl;
        if (torchOn) torchLight.intensity = 2.3f * (1f + (Mathf.PerlinNoise(Time.time * 10f, 7f) - 0.5f) * 0.4f);

        // muzzle flash
        if (muzzleT > 0) { muzzleT -= dt; muzzle.enabled = true; }
        else muzzle.enabled = false;

        // poses
        float sway = Mathf.Sin(Time.time * 1.6f) * 0.004f + Mathf.Sin(Time.time * 7f) * stickVec.magnitude * 0.004f;
        float p2 = swing > 0 ? 1f - swing / 0.5f : 0f;
        axeM.localPosition = axeBase + new Vector3(0, sway, 0);
        axeM.localEulerAngles = new Vector3(-12f + Mathf.Sin(p2 * Mathf.PI) * 85f, 0, -8f);
        recoil = Mathf.MoveTowards(recoil, 0, dt * 6f);
        float rp = reload > 0 ? Mathf.Sin((1f - reload / 1.3f) * Mathf.PI) : 0f;
        gunM.localPosition = gunBase + new Vector3(0, -rp * 0.35f + sway, -recoil * 0.07f);
        gunM.localEulerAngles = new Vector3(-recoil * 7f + rp * 25f, 0, 0);
        torchM.localPosition = torchBase + new Vector3(Mathf.Sin(Time.time * 1.3f) * 0.004f, sway, 0);

        // snow
        snow.transform.position = cam.position + new Vector3(0, 9f, 0);
        bool inside = Mathf.Abs(ptf.position.x) < 4f && Mathf.Abs(ptf.position.z) < 3f;
        if (inside != wasInside)
        {
            wasInside = inside;
            var e2 = snow.emission;
            e2.enabled = !inside;
            if (inside) snow.Clear();
        }

        if (msgT > 0) msgT -= dt;
    }

    // ------------------------------------------------------------ UI
    void OnGUI()
    {
        float s = Screen.height / 720f, W = Screen.width, H = Screen.height;
        if (sLabel == null)
        {
            sLabel = new GUIStyle(GUI.skin.label);
            sLabel.fontSize = (int)(22 * s);
            sLabel.fontStyle = FontStyle.Bold;
            sLabel.wordWrap = true;
            sLabel.normal.textColor = Color.white;
            sBtn = new GUIStyle(sLabel);
            sBtn.alignment = TextAnchor.MiddleCenter;
            sBtn.fontSize = (int)(19 * s);
            sBtn.wordWrap = false;
        }

        // goal panel
        string goal;
        if (lit) goal = "You kept the fire alive. You survived the night.";
        else if (wood >= NEED) goal = "Return to the cabin and place the wood on the campfire (USE).";
        else goal = "The fire is dying. Go outside and chop trees with the axe.\nWood: " + wood + " / " + NEED;
        var gr = new Rect(20 * s, 16 * s, 560 * s, 92 * s);
        GUI.color = new Color(0, 0, 0, 0.45f);
        GUI.DrawTexture(gr, Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(gr.x + 10 * s, gr.y + 6 * s, gr.width - 20 * s, gr.height), goal, sLabel);

        // counters
        string cnt = tool == 0 ? "AXE   WOOD " + wood : "GUN   AMMO " + mag + " / " + reserve;
        if (reload > 0) cnt = "RELOADING...";
        var cr = new Rect(W - 380 * s, 16 * s, 360 * s, 44 * s);
        GUI.color = new Color(0, 0, 0, 0.45f);
        GUI.DrawTexture(cr, Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(cr.x + 10 * s, cr.y + 6 * s, cr.width, cr.height), cnt, sLabel);

        // crosshair
        GUI.color = new Color(1, 1, 1, 0.7f);
        GUI.DrawTexture(new Rect(W / 2 - 2 * s, H / 2 - 2 * s, 4 * s, 4 * s), Texture2D.whiteTexture);
        GUI.color = Color.white;

        // prompt + message
        if (nearFire && !lit)
        {
            var pr = new Rect(W / 2 - 300 * s, H - 190 * s, 600 * s, 40 * s);
            var c = new GUIStyle(sLabel);
            c.alignment = TextAnchor.MiddleCenter;
            GUI.Label(pr, "USE: place wood on the campfire", c);
        }
        if (msgT > 0)
        {
            var c2 = new GUIStyle(sLabel);
            c2.alignment = TextAnchor.MiddleCenter;
            c2.normal.textColor = new Color(1, 0.9f, 0.7f, Mathf.Clamp01(msgT));
            GUI.Label(new Rect(W / 2 - 400 * s, 130 * s, 800 * s, 44 * s), msg, c2);
        }

        // stick
        if (stickId >= 0)
        {
            GUI.color = new Color(1, 1, 1, 0.2f);
            GUI.DrawTexture(Circ(stickOrigin.x, stickOrigin.y, 90 * s), circ);
            GUI.color = new Color(1, 1, 1, 0.4f);
            GUI.DrawTexture(Circ(stickOrigin.x + stickVec.x * 90 * s, stickOrigin.y - stickVec.y * 90 * s, 40 * s), circ);
            GUI.color = Color.white;
        }

        // buttons
        foreach (var b in btns)
        {
            GUI.color = new Color(1, 1, 1, b.held ? 0.55f : 0.25f);
            GUI.DrawTexture(b.r, circ);
            GUI.color = Color.white;
            string lab = b.id;
            if (b == bAct) lab = tool == 0 ? "CHOP" : "FIRE";
            if (b == bTorch) lab = torchOn ? "TORCH" : "TORCH\noff";
            GUI.Label(b.r, lab, sBtn);
        }
    }
}
