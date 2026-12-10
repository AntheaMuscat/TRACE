using UnityEngine;

namespace Trace.Gameplay
{
    /// <summary>
    /// Safety net on the XR rig: if the player ever drops well below the floor
    /// (falls through geometry, or walks off the edge of the set), they are put back
    /// at the spawn point instead of falling forever.
    /// </summary>
    public class FallGuard : MonoBehaviour
    {
        public Transform respawnPoint;
        [Tooltip("How far below the spawn height counts as 'fallen'.")]
        public float killDepth = 3f;

        Vector3 m_StartPos;
        Quaternion m_StartRot;

        void Start()
        {
            m_StartPos = respawnPoint != null ? respawnPoint.position + Vector3.up * 0.02f : transform.position;
            m_StartRot = transform.rotation;
        }

        void LateUpdate()
        {
            if (transform.position.y > m_StartPos.y - killDepth) return;

            // A CharacterController overrides direct position changes unless it is briefly disabled.
            var cc = GetComponent<CharacterController>();
            if (cc != null) cc.enabled = false;
            transform.SetPositionAndRotation(m_StartPos, m_StartRot);
            if (cc != null) cc.enabled = true;

            Debug.LogWarning("[TRACE] Player fell below the floor and was returned to the spawn point.");
        }
    }
}
