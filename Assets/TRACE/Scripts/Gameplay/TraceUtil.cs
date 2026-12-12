using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Trace.Gameplay
{
    /// <summary>Shared helpers: finding children by name, transparent materials, procedural textures.</summary>
    public static class TraceUtil
    {
        /// <summary>Finds a descendant whose name is <paramref name="name"/> (or starts with it).</summary>
        /// <summary>
        /// Gives a held tool a fixed grip so its working end (lens, beam, tip) always points away
        /// from the hand, instead of keeping whatever angle it had when it was picked up.
        /// </summary>
        public static void PointingGrip(XRGrabInteractable grab, Vector3 workingEnd)
        {
            if (grab == null) return;
            var t = grab.transform;
            var body = t.GetComponent<Renderer>();
            Vector3 center = body != null ? body.bounds.center : t.position;
            Vector3 dir = workingEnd - center;
            if (dir.sqrMagnitude < 1e-6f) return;
            dir.Normalize();
            Vector3 up = Mathf.Abs(Vector3.Dot(dir, Vector3.up)) < 0.95f ? Vector3.up : -t.forward;

            var grip = new GameObject("Grip Point").transform;
            grip.SetParent(t, false);
            grip.position = center;
            grip.rotation = Quaternion.LookRotation(dir, up);
            grab.attachTransform = grip;
            grab.useDynamicAttach = false;
        }

        public static Transform FindChild(Transform root, string name)
        {
            return Find(root, name, true) ?? Find(root, name, false);
        }

        static Transform Find(Transform t, string name, bool exact)
        {
            if (exact ? t.name == name : t.name.StartsWith(name)) return t;
            foreach (Transform c in t)
            {
                var f = Find(c, name, exact);
                if (f != null) return f;
            }
            return null;
        }

        public static Renderer FindRenderer(Transform root, string name)
        {
            var t = FindChild(root, name);
            return t != null ? t.GetComponent<Renderer>() : null;
        }

        /// <summary>Combined world bounds of every renderer under a transform.</summary>
        public static Bounds WorldBounds(Transform root)
        {
            var rs = root.GetComponentsInChildren<Renderer>();
            if (rs.Length == 0) return new Bounds(root.position, Vector3.zero);
            var b = rs[0].bounds;
            for (int i = 1; i < rs.Length; i++) b.Encapsulate(rs[i].bounds);
            return b;
        }

        /// <summary>A URP Unlit material set up for alpha blending.</summary>
        public static Material TransparentUnlit(Texture tex, Color color)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            var m = new Material(shader);
            m.SetFloat("_Surface", 1f);
            m.SetFloat("_Blend", 0f);
            m.SetOverrideTag("RenderType", "Transparent");
            m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            m.SetInt("_ZWrite", 0);
            m.SetFloat("_Cull", 0f);
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            m.renderQueue = (int)RenderQueue.Transparent;
            if (tex != null) m.SetTexture("_BaseMap", tex);
            m.SetColor("_BaseColor", color);
            return m;
        }

        static Texture2D s_Fingerprint;

        /// <summary>Procedural fingerprint: curved ridges fading out in an oval.</summary>
        public static Texture2D Fingerprint()
        {
            if (s_Fingerprint != null) return s_Fingerprint;
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = (x - size * 0.5f) / (size * 0.5f);
                float v = (y - size * 0.45f) / (size * 0.5f);
                float oval = 1f - Mathf.Clamp01(Mathf.Sqrt(u * u / 0.55f + v * v / 0.8f));
                float r = Mathf.Sqrt(u * u * 1.6f + (v + 0.25f) * (v + 0.25f));
                float swirl = Mathf.Sin(r * 46f + Mathf.Sin(u * 6f) * 1.2f + Mathf.PerlinNoise(x * 0.08f, y * 0.08f) * 2.5f);
                float ridge = Mathf.SmoothStep(0.1f, 0.7f, swirl);
                float a = Mathf.Clamp01(ridge * Mathf.SmoothStep(0f, 0.35f, oval));
                px[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255));
            }
            tex.SetPixels32(px);
            tex.Apply();
            s_Fingerprint = tex;
            return tex;
        }

        /// <summary>Short generated tones so the project needs no audio files.</summary>
        public static AudioClip Tone(string name, float freq, float length, bool buzz = false)
        {
            int rate = 44100, n = Mathf.CeilToInt(rate * length);
            var data = new float[n];
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / rate;
                float env = Mathf.Clamp01(t * 80f) * Mathf.Clamp01((length - t) * 12f);
                float s = Mathf.Sin(2f * Mathf.PI * freq * t);
                if (buzz) s = Mathf.Sign(s) * 0.5f + Mathf.Sin(2f * Mathf.PI * freq * 1.5f * t) * 0.3f;
                data[i] = s * env * 0.25f;
            }
            var clip = AudioClip.Create(name, n, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
