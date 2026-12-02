using UnityEngine;

namespace PitLaneDreams.UI
{
    /// <summary>
    /// The living backdrop of the main menu: the camera drifts slowly around the car in the garage, the crew
    /// hold their pit-stop poses and the garage lights breathe a little.
    /// </summary>
    public class MenuScene : MonoBehaviour
    {
        public Transform focus;
        public Animator[] crew;
        public string[] crewStates;
        public Light[] flicker;
        public float radius = 6.2f, height = 1.45f, arc = 22f, speed = 0.06f;
        public float baseYaw = 140f;
        public Vector3 aimOffset = new Vector3(-1.1f, 0.35f, 0f);

        float _t;
        float[] _base;

        void Start()
        {
            for (int i = 0; crew != null && i < crew.Length; i++)
                if (crew[i] && crewStates != null && i < crewStates.Length)
                    crew[i].Play(crewStates[i], 0, Random.value);
            if (flicker != null)
            {
                _base = new float[flicker.Length];
                for (int i = 0; i < flicker.Length; i++) _base[i] = flicker[i] ? flicker[i].intensity : 0f;
            }
        }

        /// <summary>Camera pose at time t (also used by the editor to frame the saved scene).</summary>
        public void ApplyPose(Camera cam, float t)
        {
            float yaw = baseYaw + Mathf.Sin(t * speed * Mathf.PI * 2f) * arc;
            var dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            var pos = focus.position + dir * radius + Vector3.up * (height + Mathf.Sin(t * 0.23f) * 0.12f);
            cam.transform.position = pos;
            // aim a little to the left of the car so it sits in the free right side of the screen
            var right = Vector3.Cross(Vector3.up, (focus.position - pos).normalized);
            cam.transform.rotation = Quaternion.LookRotation(focus.position + right * aimOffset.x + Vector3.up * aimOffset.y - pos);
        }

        void LateUpdate()
        {
            var cam = Camera.main;
            if (!cam || !focus) return;
            _t += Time.unscaledDeltaTime;
            ApplyPose(cam, _t);
            for (int i = 0; flicker != null && i < flicker.Length; i++)
                if (flicker[i]) flicker[i].intensity = _base[i] * (0.94f + 0.06f * Mathf.PerlinNoise(_t * 2.3f, i));
        }
    }
}
