using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>
/// Builds the glowing tip: an additive core sphere, a sparkle particle system and the
/// materials they need. Kept out of SceneWiringSetup because it is pure asset work.
/// </summary>
public static class WandFxSetup
{
    private const string Dir = "Assets/Models/ElderWand";
    private const string SparkleTex = Dir + "/sparkle.png";
    private const string CoreMat = Dir + "/WandCore.mat";
    private const string SparkMat = Dir + "/WandSparkle.mat";
    private const string TrailMat = Dir + "/WandTrail.mat";
    private const string PoolMat = Dir + "/WandLightPool.mat";

    /// <summary>Creates Core and Sparkles under <paramref name="tip"/> and returns them.</summary>
    public static void Build(Transform tip, out Transform core, out ParticleSystem sparkles)
    {
        EnsureAssets();

        // ---- glowing core ----
        Transform existing = tip.Find("Core");
        if (existing == null)
        {
            GameObject sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            sphere.name = "Core";
            Object.DestroyImmediate(sphere.GetComponent<Collider>());
            sphere.transform.SetParent(tip, false);
            existing = sphere.transform;
        }
        existing.localPosition = Vector3.zero;
        existing.localScale = Vector3.one * 0.012f;
        core = existing;

        Renderer cr = core.GetComponent<Renderer>();
        cr.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(CoreMat);
        cr.shadowCastingMode = ShadowCastingMode.Off;
        cr.receiveShadows = false;

        // ---- sparkles ----
        Transform st = tip.Find("Sparkles");
        if (st == null)
        {
            GameObject go = new GameObject("Sparkles");
            go.transform.SetParent(tip, false);
            go.AddComponent<ParticleSystem>();
            st = go.transform;
        }
        sparkles = st.GetComponent<ParticleSystem>();
        Configure(sparkles);

        BuildLightPool(tip);
    }

    /// <summary>
    /// A quad that gets laid onto real geometry to fake light spilling on the room.
    /// Additive, unlit, no shadows - it only ever brightens what is behind it.
    /// </summary>
    private static void BuildLightPool(Transform tip)
    {
        Transform pool = tip.Find("LightPool");
        if (pool == null)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "LightPool";
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(tip, false);
            pool = go.transform;
        }

        pool.localScale = Vector3.one * 0.4f;

        Renderer r = pool.GetComponent<Renderer>();
        r.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(PoolMat);
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.enabled = false;               // WandLightSpill switches it on while you speak
    }

    private static void Configure(ParticleSystem ps)
    {
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        ParticleSystem.MainModule main = ps.main;
        main.duration = 3f;
        main.loop = true;
        // Long, varied lifetimes: sparks that linger and fade read as magic; short uniform
        // ones read as a spray can.
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.0f, 2.6f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.02f, 0.18f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.0012f, 0.007f);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new ParticleSystem.MinMaxGradient(
            new Color(1f, 0.98f, 0.90f), new Color(1f, 0.72f, 0.28f));
        main.gravityModifier = new ParticleSystem.MinMaxCurve(-0.05f, 0.02f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 260;
        main.playOnAwake = true;

        ParticleSystem.EmissionModule em = ps.emission;
        em.enabled = true;
        em.rateOverTime = 0f;                       // WandTipGlow drives this
        // Irregular clusters on top of the steady rate - evenness is what looks cheap.
        em.SetBursts(new[] {
            new ParticleSystem.Burst(0.0f, (short)2, (short)6, 1, 0.35f),
            new ParticleSystem.Burst(1.3f, (short)1, (short)4, 1, 0.5f),
        });

        ParticleSystem.ShapeModule sh = ps.shape;
        sh.enabled = true;
        sh.shapeType = ParticleSystemShapeType.Sphere;
        sh.radius = 0.004f;

        // Swirl around the wand axis - the single strongest "magic" cue.
        ParticleSystem.VelocityOverLifetimeModule vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.space = ParticleSystemSimulationSpace.Local;
        vel.orbitalX = new ParticleSystem.MinMaxCurve(-0.5f, 0.5f);
        vel.orbitalY = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
        vel.radial = new ParticleSystem.MinMaxCurve(-0.02f, 0.04f);

        // Drag, so sparks decelerate and hang in the air instead of flying off.
        ParticleSystem.LimitVelocityOverLifetimeModule lim = ps.limitVelocityOverLifetime;
        lim.enabled = true;
        lim.dampen = 0.5f;
        lim.limit = new ParticleSystem.MinMaxCurve(0.08f);

        // White-hot to gold to deep amber to gone. A single colour looks flat.
        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient g = new Gradient();
        g.SetKeys(
            new[] {
                new GradientColorKey(new Color(1f, 1f, 0.95f), 0f),
                new GradientColorKey(new Color(1f, 0.85f, 0.45f), 0.35f),
                new GradientColorKey(new Color(1f, 0.55f, 0.15f), 0.75f),
                new GradientColorKey(new Color(0.8f, 0.3f, 0.05f), 1f),
            },
            new[] {
                new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.08f),
                new GradientAlphaKey(0.85f, 0.5f), new GradientAlphaKey(0f, 1f),
            });
        col.color = new ParticleSystem.MinMaxGradient(g);

        ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 0.1f), new Keyframe(0.12f, 1f),
            new Keyframe(0.45f, 0.6f), new Keyframe(1f, 0f)));

        // Slow tumble makes the star glints twinkle instead of sitting still.
        ParticleSystem.RotationOverLifetimeModule rot = ps.rotationOverLifetime;
        rot.enabled = false;
        rot.z = new ParticleSystem.MinMaxCurve(-90f, 90f);

        ParticleSystem.NoiseModule noise = ps.noise;
        noise.enabled = true;
        noise.strength = new ParticleSystem.MinMaxCurve(0.04f, 0.16f);
        noise.frequency = 0.9f;
        noise.scrollSpeed = 0.35f;
        noise.damping = true;
        noise.octaveCount = 2;

        // Streaks. Only a third of the sparks get one, so it stays airy.
        ParticleSystem.TrailModule tr = ps.trails;
        tr.enabled = true;
        tr.mode = ParticleSystemTrailMode.PerParticle;
        tr.ratio = 0.2f;
        tr.lifetime = new ParticleSystem.MinMaxCurve(0.18f);
        tr.minVertexDistance = 0.002f;
        tr.dieWithParticles = true;
        tr.inheritParticleColor = true;
        tr.sizeAffectsWidth = true;
        tr.widthOverTrail = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
            new Keyframe(0f, 1f), new Keyframe(1f, 0f)));

        ParticleSystemRenderer r = ps.GetComponent<ParticleSystemRenderer>();
        r.renderMode = ParticleSystemRenderMode.Billboard;
        r.sharedMaterial = AssetDatabase.LoadAssetAtPath<Material>(SparkMat);
        r.trailMaterial = AssetDatabase.LoadAssetAtPath<Material>(TrailMat);
        r.shadowCastingMode = ShadowCastingMode.Off;
        r.receiveShadows = false;
        r.sortMode = ParticleSystemSortMode.None;
    }

    private static void EnsureAssets()
    {
        Directory.CreateDirectory(Dir);

        if (AssetDatabase.LoadAssetAtPath<Texture2D>(SparkleTex) == null)
        {
            // A glowing mote, not a drawn star. Film magic is out-of-focus embers:
            // a small hot core inside a wide, gentle halo. The four-point glint is
            // videogame iconography and reads as cheap however well it is animated.
            const int n = 128;
            Texture2D tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
            float half = n / 2f;
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    float dx = (x - half) / half, dy = (y - half) / half;
                    float r = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy));

                    // Gaussian-ish halo, wide and soft.
                    float halo = Mathf.Exp(-r * r * 7.5f);
                    // Small bright core so it still has a defined centre under bloom.
                    float core = Mathf.Exp(-r * r * 90f);

                    float a = Mathf.Clamp01(halo * 0.55f + core * 0.85f);
                    a *= Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.75f, 1f, r)); // clean edge

                    // Premultiplied: the falloff has to live in the COLOUR, not only in
                    // alpha. Additive blending ignores alpha, so a white-with-alpha texture
                    // lights the whole quad evenly - which is why the light pool showed up
                    // as a glowing rectangle instead of a soft circle.
                    tex.SetPixel(x, y, new Color(a, a, a, a));
                }
            tex.Apply();
            File.WriteAllBytes(SparkleTex, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            AssetDatabase.ImportAsset(SparkleTex);

            if (AssetImporter.GetAtPath(SparkleTex) is TextureImporter ti)
            {
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.mipmapEnabled = false;
                ti.maxTextureSize = 128;
                ti.SaveAndReimport();
            }
        }

        MakeAdditive(CoreMat, "Universal Render Pipeline/Unlit", null);
        MakeAdditive(SparkMat, "Universal Render Pipeline/Particles/Unlit",
                     AssetDatabase.LoadAssetAtPath<Texture2D>(SparkleTex));
        MakeAdditive(TrailMat, "Universal Render Pipeline/Particles/Unlit", null);
        MakeAdditive(PoolMat, "Universal Render Pipeline/Unlit",
                     AssetDatabase.LoadAssetAtPath<Texture2D>(SparkleTex));
    }

    private static void MakeAdditive(string path, string shaderName, Texture2D tex)
    {
        Shader shader = Shader.Find(shaderName);
        if (shader == null) { Debug.LogError($"[WandFx] Shader not found: {shaderName}"); return; }

        Material m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        m.shader = shader;

        // Additive: light adds to what is behind it, which is what makes it read as glow.
        m.SetFloat("_Surface", 1f);                       // transparent
        m.SetFloat("_Blend", 2f);                         // additive
        m.SetFloat("_SrcBlend", (float)BlendMode.One);
        m.SetFloat("_DstBlend", (float)BlendMode.One);
        m.SetFloat("_ZWrite", 0f);
        m.SetFloat("_Cull", (float)CullMode.Off);
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        m.renderQueue = (int)RenderQueue.Transparent;
        m.SetColor("_BaseColor", new Color(1f, 0.92f, 0.70f, 1f));
        if (tex != null) m.SetTexture("_BaseMap", tex);

        EditorUtility.SetDirty(m);
    }
}
