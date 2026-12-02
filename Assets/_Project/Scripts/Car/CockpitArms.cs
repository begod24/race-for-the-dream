using UnityEngine;

namespace PitLaneDreams.Car
{
    /// <summary>
    /// The driver's arms follow the gloves on the steering wheel: each arm (modelled along +Z from the shoulder)
    /// is aimed at its glove and stretched to reach it, so turning the wheel moves the hands and arms together.
    /// </summary>
    public class CockpitArms : MonoBehaviour
    {
        Transform _armL, _armR, _gloveL, _gloveR;
        float _lenL, _lenR;
        Vector3 _scaleL, _scaleR;

        public void Init(CarVisuals v)
        {
            _armL = v.Find("Driver_Arm_L");
            _armR = v.Find("Driver_Arm_R");
            _gloveL = v.Find("Driver_Glove_L");
            _gloveR = v.Find("Driver_Glove_R");
            if (v.steeringWheel)
            {
                if (_gloveL) _gloveL.SetParent(v.steeringWheel, true);
                if (_gloveR) _gloveR.SetParent(v.steeringWheel, true);
            }
            if (_armL && _gloveL) { _lenL = Reach(_armL, _gloveL); _scaleL = _armL.localScale; }
            if (_armR && _gloveR) { _lenR = Reach(_armR, _gloveR); _scaleR = _armR.localScale; }
        }

        // the arm meshes are exported with their rest length equal to the shoulder -> glove distance
        static float Reach(Transform arm, Transform glove) => Mathf.Max(0.05f, Vector3.Distance(arm.position, glove.position));

        void LateUpdate() => Step();

        public void Step()
        {
            Aim(_armL, _gloveL, _lenL, _scaleL);
            Aim(_armR, _gloveR, _lenR, _scaleR);
        }

        void Aim(Transform arm, Transform glove, float rest, Vector3 scale)
        {
            if (!arm || !glove) return;
            var to = glove.position - arm.position;
            if (to.sqrMagnitude < 1e-4f) return;
            arm.rotation = Quaternion.LookRotation(to, transform.up);
            arm.localScale = new Vector3(scale.x, scale.y, scale.z * to.magnitude / rest);
        }
    }
}
