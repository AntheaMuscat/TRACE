using System.Collections;
using Trace.Core;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace Trace.Gameplay
{
    /// <summary>
    /// Handheld evidence camera. The back screen shows a live view; pulling the trigger
    /// photographs the evidence item in frame. Distance decides the photo type:
    /// over 1.5 m overall, 0.6-1.5 m mid-range, under 0.6 m close-up (needs the scale ruler).
    /// </summary>
    [RequireComponent(typeof(XRGrabInteractable))]
    public class ForensicCamera : MonoBehaviour
    {
        public float overallDistance = 1.5f;
        public float closeUpDistance = 0.6f;
        public float aimAngle = 15f;
        public float maxRange = 5f;

        XRGrabInteractable m_Grab;
        Transform m_Lens;
        Camera m_ViewCam;
        RenderTexture m_Texture;
        Light m_Flash;
        AudioSource m_Audio;

        public int PhotosTaken { get; private set; }

        void Awake()
        {
            m_Grab = GetComponent<XRGrabInteractable>();
            var body = GetComponent<Renderer>();
            var glass = TraceUtil.FindRenderer(transform, "Camera_LensGlass");
            var screen = TraceUtil.FindRenderer(transform, "Camera_Screen");

            Vector3 lensPos = glass != null ? glass.bounds.center : transform.position;
            Vector3 dir = (body != null && glass != null) ? (lensPos - body.bounds.center).normalized : transform.forward;
            Vector3 up = Mathf.Abs(Vector3.Dot(dir, transform.up)) < 0.9f ? transform.up : Vector3.up;

            m_Lens = new GameObject("Lens Point").transform;
            m_Lens.SetParent(transform, false);
            m_Lens.position = lensPos;
            m_Lens.rotation = Quaternion.LookRotation(dir, up);
            TraceUtil.PointingGrip(m_Grab, lensPos);

            m_Texture = new RenderTexture(320, 240, 16) { name = "TRACE Camera View" };
            m_ViewCam = m_Lens.gameObject.AddComponent<Camera>();
            m_ViewCam.fieldOfView = 50f;
            m_ViewCam.nearClipPlane = 0.03f;
            m_ViewCam.targetTexture = m_Texture;

            if (screen != null)
            {
                var m = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
                m.SetTexture("_BaseMap", m_Texture);
                screen.material = m;
            }

            var f = new GameObject("Flash");
            f.transform.SetParent(m_Lens, false);
            m_Flash = f.AddComponent<Light>();
            m_Flash.type = LightType.Point;
            m_Flash.range = 4f;
            m_Flash.intensity = 0f;

            m_Audio = gameObject.AddComponent<AudioSource>();
            m_Audio.spatialBlend = 1f;
            m_Audio.clip = TraceUtil.Tone("Shutter", 1800f, 0.06f);
        }

        void OnEnable() { m_Grab.activated.AddListener(OnActivated); }
        void OnDisable() { m_Grab.activated.RemoveListener(OnActivated); }

        void OnActivated(ActivateEventArgs args) { TakePhoto(); }

        public void TakePhoto()
        {
            StartCoroutine(FlashRoutine());
            m_Audio.Play();
            PhotosTaken++;

            var pm = ProcedureManager.Instance;
            if (pm == null || !pm.Started) return;

            EvidenceItem best = null;
            float bestAngle = aimAngle, bestDist = 0f;
            foreach (var e in pm.Evidence)
            {
                if (e == null || !e.Discovered || !e.gameObject.activeInHierarchy) continue;
                Vector3 v = e.Center - m_Lens.position;
                float a = Vector3.Angle(m_Lens.forward, v);
                if (a < bestAngle && v.magnitude <= maxRange)
                {
                    best = e; bestAngle = a; bestDist = v.magnitude;
                }
            }

            if (best == null)
            {
                pm.Info("No found evidence in frame. Aim the camera at a marked item.");
                return;
            }

            ProcedureAction action;
            if (best.Type == EvidenceType.LatentPrint && best.PrintDeveloped && !best.DevelopedPrintPhotographed && bestDist < closeUpDistance)
                action = ProcedureAction.PhotographDevelopedPrint;
            else if (bestDist > overallDistance) action = ProcedureAction.PhotographOverall;
            else if (bestDist > closeUpDistance) action = ProcedureAction.PhotographMidRange;
            else action = ProcedureAction.PhotographCloseUp;

            bool closeUp = action == ProcedureAction.PhotographCloseUp || action == ProcedureAction.PhotographDevelopedPrint;
            if (closeUp && !ScaleRuler.IsNear(best.Center, 0.3f))
            {
                pm.Flag(MistakeType.NoScaleInPhoto, best, "Close-up photos need the scale ruler placed next to the evidence.", action);
                return;
            }

            pm.TryAction(action, best);
        }

        IEnumerator FlashRoutine()
        {
            m_Flash.intensity = 3f;
            yield return new WaitForSeconds(0.08f);
            m_Flash.intensity = 0f;
        }

        void OnDestroy()
        {
            if (m_Texture != null) m_Texture.Release();
        }
    }
}
