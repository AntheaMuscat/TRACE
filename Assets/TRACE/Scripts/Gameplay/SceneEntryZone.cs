using Trace.Core;
using Unity.XR.CoreUtils;
using UnityEngine;

namespace Trace.Gameplay
{
    /// <summary>
    /// The apartment doorway. Entering before signing the log and putting on full PPE is a
    /// mistake: Training mode sends the player back to the hallway, Assessment mode records it.
    /// </summary>
    public class SceneEntryZone : MonoBehaviour
    {
        public Transform returnPoint;

        Bounds m_Zone;
        float m_Cooldown;
        bool m_Flagged;

        void Start()
        {
            var r = GetComponent<Renderer>();
            m_Zone = r != null ? r.bounds : new Bounds(transform.position, new Vector3(1f, 2f, 0.6f));
            if (r != null) r.enabled = false;
            foreach (var c in GetComponentsInChildren<Collider>()) c.enabled = false;
        }

        void Update()
        {
            var pm = ProcedureManager.Instance;
            var cam = Camera.main;
            if (pm == null || cam == null) return;
            if (m_Cooldown > 0f) { m_Cooldown -= Time.deltaTime; return; }
            if (!m_Zone.Contains(cam.transform.position)) return;

            bool ready = pm.Started && pm.LogSigned && (pm.PPE == null || pm.PPE.FullyEquipped);
            if (ready) return;

            m_Cooldown = 2f;
            if (!pm.Started)
            {
                pm.Info("Choose Training or Assessment mode on the panel first.");
                SendBack();
                return;
            }

            if (pm.Mode == SimulationMode.Training)
            {
                pm.Flag(MistakeType.EnteredWithoutSigningLog, null,
                    "You must sign the entry log and put on gloves, mask and overshoes before entering the scene.",
                    ProcedureAction.SignEntryLog);
                SendBack();
            }
            else if (!m_Flagged)
            {
                m_Flagged = true;
                pm.Flag(MistakeType.EnteredWithoutSigningLog, null,
                    "Entered the scene without signing the log and wearing full PPE.", ProcedureAction.SignEntryLog);
            }
        }

        void SendBack()
        {
            var origin = FindFirstObjectByType<XROrigin>();
            if (origin == null || returnPoint == null) return;
            origin.MoveCameraToWorldLocation(returnPoint.position + Vector3.up * origin.CameraInOriginSpaceHeight);
        }
    }
}
