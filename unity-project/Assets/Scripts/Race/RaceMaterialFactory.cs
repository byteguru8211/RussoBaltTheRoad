using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

public static class RaceMaterialFactory
{
    private static Texture2D sharedSmokeAtlas;
    private static int sharedSmokeAtlasReferences;

    public static Texture2D AcquireSmokeAtlas()
    {
        if (sharedSmokeAtlas == null)
            sharedSmokeAtlas = CreateSmokeAtlas();
        sharedSmokeAtlasReferences++;
        return sharedSmokeAtlas;
    }

    public static void ReleaseSmokeAtlas(Texture2D atlas)
    {
        if (atlas == null || atlas != sharedSmokeAtlas || sharedSmokeAtlasReferences <= 0)
            return;
        sharedSmokeAtlasReferences--;
        if (sharedSmokeAtlasReferences != 0)
            return;
        UnityEngine.Object.Destroy(sharedSmokeAtlas);
        sharedSmokeAtlas = null;
    }

    public static void ConfigureSmokeAtlas(ParticleSystem system)
    {
        if (system == null)
            return;
        ParticleSystem.TextureSheetAnimationModule textureSheet = system.textureSheetAnimation;
        textureSheet.enabled = true;
        textureSheet.numTilesX = 2;
        textureSheet.numTilesY = 2;
        textureSheet.rowMode = ParticleSystemAnimationRowMode.Random;
        textureSheet.startFrame = new ParticleSystem.MinMaxCurve(0f, 1f);
        textureSheet.timeMode = ParticleSystemAnimationTimeMode.FPS;
        textureSheet.fps = 0f;
        ParticleSystemRenderer renderer = system.GetComponent<ParticleSystemRenderer>();
        if (renderer != null)
            renderer.flip = new Vector2(Random.value < 0.5f ? -1f : 1f, Random.value < 0.5f ? -1f : 1f);
    }

    private static Texture2D CreateSmokeAtlas()
    {
        const int atlasSize = 128;
        const int tileSize = 64;
        const int transparentBorder = 6;
        Texture2D texture = new Texture2D(atlasSize, atlasSize, TextureFormat.RGBA32, false, false)
        {
            name = "SharedSoftSmokeAtlas2x2",
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            anisoLevel = 1
        };
        Color[] pixels = new Color[atlasSize * atlasSize];
        for (int y = 0; y < atlasSize; y++)
        {
            int tileY = y / tileSize;
            int localY = y % tileSize;
            for (int x = 0; x < atlasSize; x++)
            {
                int tileX = x / tileSize;
                int localX = x % tileSize;
                int index = y * atlasSize + x;
                if (localX < transparentBorder || localX >= tileSize - transparentBorder
                    || localY < transparentBorder || localY >= tileSize - transparentBorder)
                {
                    pixels[index] = new Color(1f, 1f, 1f, 0f);
                    continue;
                }

                float nx = (localX + 0.5f) / tileSize * 2f - 1f;
                float ny = (localY + 0.5f) / tileSize * 2f - 1f;
                float radius = Mathf.Sqrt(nx * nx + ny * ny);
                float angle = Mathf.Atan2(ny, nx);
                float phase = (tileX + tileY * 2) * 1.37f;
                float irregularRadius = 0.77f
                    + Mathf.Sin(angle * 3f + phase) * 0.055f
                    + Mathf.Sin(angle * 5f - phase * 0.7f) * 0.035f;
                float mask = Mathf.Clamp01(1f - radius / irregularRadius);
                float softMask = mask * mask * (3f - 2f * mask);
                float wisps = 0.88f
                    + Mathf.Sin(nx * 5.4f + ny * 2.2f + phase) * 0.075f
                    + Mathf.Sin(ny * 7.1f - nx * 1.6f - phase) * 0.045f;
                pixels[index] = new Color(1f, 1f, 1f, softMask * Mathf.Clamp01(wisps));
            }
        }
        texture.SetPixels(pixels);
        texture.Apply(false, false);
        return texture;
    }

    private static bool SupportsSoftParticles()
    {
        if (!QualitySettings.softParticles)
            return false;
        switch (Application.platform)
        {
            case RuntimePlatform.WindowsEditor:
            case RuntimePlatform.WindowsPlayer:
            case RuntimePlatform.LinuxEditor:
            case RuntimePlatform.LinuxPlayer:
            case RuntimePlatform.OSXEditor:
            case RuntimePlatform.OSXPlayer:
                return true;
            default:
                return false;
        }
    }

    public static Material CreateLit(string name, Color color, float smoothness, float metallic = 0f)
    {
        Material template = Resources.Load<Material>("Effects/URPLit");
        Shader shader = template != null ? template.shader : Shader.Find("Universal Render Pipeline/Lit");
        if (shader == null) shader = Shader.Find("Standard");
        Material material = new Material(shader) { name = name };
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
        if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", smoothness);
        if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", metallic);
        material.enableInstancing = true;
        return material;
    }

    public static Material CreateUnlit(string name, Color color)
    {
        Material template = Resources.Load<Material>("Effects/URPUnlit");
        Shader shader = template != null ? template.shader : Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Unlit/Color");
        Material material = new Material(shader) { name = name };
        if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", color);
        if (material.HasProperty("_Color")) material.SetColor("_Color", color);
        material.enableInstancing = true;
        return material;
    }

    public static Material CreateSurface(string name, string texturePrefix, Color tint, float tileMeters, float smoothness, List<Texture2D> generatedTextures, Dictionary<Texture2D, Texture2D> normalCache = null, Dictionary<Texture2D, Texture2D> roughnessCache = null)
    {
        Material material = CreateLit(name, tint, smoothness);
        Texture2D baseMap = Resources.Load<Texture2D>($"Textures/{texturePrefix}_basecolor");
        Texture2D normalMap = Resources.Load<Texture2D>($"Textures/{texturePrefix}_normal");
        Texture2D roughnessMap = Resources.Load<Texture2D>($"Textures/{texturePrefix}_roughness");
        if (baseMap != null)
        {
            material.SetTexture("_BaseMap", baseMap);
            material.EnableKeyword("_BASEMAP");
        }
        if (normalMap != null)
        {
            material.SetTexture("_BumpMap", EnsureLinearCopy(normalMap, generatedTextures, normalCache));
            material.SetFloat("_BumpScale", 0.7f);
            SetLocalKeyword(material, "_NORMALMAP", true);
        }
        if (roughnessMap != null)
        {
            Texture2D packed;
            if (roughnessCache != null && roughnessCache.TryGetValue(roughnessMap, out packed)) { }
            else
            {
                packed = PackRoughness(roughnessMap, generatedTextures);
                if (roughnessCache != null) roughnessCache.Add(roughnessMap, packed);
            }
            material.SetTexture("_MetallicGlossMap", packed);
            material.SetFloat("_Metallic", 0f);
            material.SetFloat("_Smoothness", 1f);
            SetLocalKeyword(material, "_METALLICSPECGLOSSMAP", true);
        }
        SetWorldTiling(material, tileMeters);
        return material;
    }

    // URP 17 declares its surface keywords as local, and Material.EnableKeyword does not
    // touch those: without this the roughness map was ignored and every surface stayed at
    // full smoothness, mirroring the sky like wet ice.
    public static void SetLocalKeyword(Material material, string keyword, bool enabled)
    {
        if (material == null) return;
        Shader shader = material.shader;
        if (shader != null && shader.keywordSpace.FindKeyword(keyword).isValid)
        {
            material.SetKeyword(new LocalKeyword(shader, keyword), enabled);
            return;
        }
        if (enabled) material.EnableKeyword(keyword);
        else material.DisableKeyword(keyword);
    }

    public static void SetWorldTiling(Material material, float metersPerTile)
    {
        Vector2 scale = new Vector2(1f / Mathf.Max(0.1f, metersPerTile), 1f / Mathf.Max(0.1f, metersPerTile));
        foreach (string property in new[] { "_BaseMap", "_BumpMap", "_MetallicGlossMap", "_EmissionMap", "_OcclusionMap" })
        {
            if (material.HasProperty(property)) material.SetTextureScale(property, scale);
        }
    }

    public static void MakeTransparent(Material material, Color color, int queue = 3000)
    {
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_SrcBlendAlpha", (float)BlendMode.SrcAlpha);
        material.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.SetFloat("_AlphaClip", 0f);
        material.SetFloat("_Cull", 0f);
        material.renderQueue = queue;
        material.SetOverrideTag("RenderType", "Transparent");
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.EnableKeyword("_ALPHAMODULATE_ON");
        material.DisableKeyword("_ALPHATEST_ON");
        material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
    }

    public static Material CreateParticle(string name, Color color, Texture2D texture)
    {
        Shader shader = Resources.Load<Shader>("Effects/RussoBaltParticleUnlit");
        if (shader == null)
        {
            Material template = Resources.Load<Material>("Effects/URPParticleUnlit");
            shader = template != null ? template.shader : Shader.Find("Universal Render Pipeline/Particles/Unlit");
        }
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
        Material material = new Material(shader) { name = name };
        material.SetColor("_BaseColor", color);
        if (material.HasProperty("_BaseMap_ST")) material.SetVector("_BaseMap_ST", new Vector4(1f, 1f, 0f, 0f));
        if (texture != null)
        {
            material.SetTexture("_BaseMap", texture);
            material.EnableKeyword("_BASEMAP_ON");
        }
        if (shader.name == "RussoBalt/Particles/SoftUnlit")
        {
            material.renderQueue = 3000;
            material.SetOverrideTag("RenderType", "Transparent");
        }
        else
        {
            MakeTransparent(material, color);
        }
        bool softParticles = SupportsSoftParticles();
        material.SetFloat("_SoftParticlesEnabled", softParticles ? 1f : 0f);
        material.SetFloat("_SoftParticlesNearFadeDistance", 0.1f);
        material.SetFloat("_SoftParticlesFarFadeDistance", 1.5f);
        if (softParticles) material.EnableKeyword("_SOFTPARTICLES_ON");
        else material.DisableKeyword("_SOFTPARTICLES_ON");
        return material;
    }

    private static Texture2D EnsureLinearCopy(Texture2D source, List<Texture2D> generatedTextures, Dictionary<Texture2D, Texture2D> cache)
    {
        if (cache != null && cache.TryGetValue(source, out Texture2D cached)) return cached;
        Texture2D copy = CopyTextureRaw(source);
        copy.name = source.name + "_LinearNormal";
        generatedTextures.Add(copy);
        if (cache != null) cache.Add(source, copy);
        return copy;
    }

    private static Texture2D CopyTextureRaw(Texture2D source)
    {
        Texture2D copy = new Texture2D(source.width, source.height, source.format, source.mipmapCount > 1, true)
        {
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Trilinear
        };
        Graphics.CopyTexture(source, copy);
        return copy;
    }

    private static Texture2D PackRoughness(Texture2D source, List<Texture2D> generatedTextures)
    {
        Texture2D raw = CopyTextureRaw(source);
        Color[] pixels = raw.GetPixels();
        UnityEngine.Object.DestroyImmediate(raw);
        Texture2D packed = new Texture2D(source.width, source.height, TextureFormat.RGBA32, true, true)
        {
            name = source.name + "_PackedRoughness",
            wrapMode = TextureWrapMode.Repeat,
            filterMode = FilterMode.Trilinear
        };
        for (int i = 0; i < pixels.Length; i++)
        {
            float roughness = Mathf.Clamp01(pixels[i].r);
            pixels[i] = new Color(0f, roughness, roughness, 1f - roughness);
        }
        packed.SetPixels(pixels);
        packed.Apply(true, false);
        generatedTextures.Add(packed);
        return packed;
    }
}
