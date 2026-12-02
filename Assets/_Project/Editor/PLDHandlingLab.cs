using System;
using PitLaneDreams.Car;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace PitLaneDreams.EditorTools
{
    /// <summary>
    /// Edit-mode handling lab (no Play mode): spawns the car on a flat skid pad in a preview scene and steps the
    /// physics by hand. Used to tune cornering on/off throttle, reversing and damage.
    /// </summary>
    public static class PLDHandlingLab
    {
        const string CarPrefab = "Assets/_Project/Prefabs/Car/PLD_Car.prefab";
        public const float Dt = 0.01f;

        public class Rig : IDisposable
        {
            public Scene Scene;
            public PhysicsScene Physics;
            public GameObject Go;
            public CarController Car;
            public Rigidbody Body;
            readonly SimulationMode _prevMode;

            public Rig(int assist)
            {
                _prevMode = UnityEngine.Physics.simulationMode;
                UnityEngine.Physics.simulationMode = SimulationMode.Script;
                Scene = EditorSceneManager.NewPreviewScene();
                Physics = Scene.GetPhysicsScene();
                var ground = new GameObject("Ground");
                var bc = ground.AddComponent<BoxCollider>();
                bc.size = new Vector3(6000f, 1f, 6000f);
                ground.transform.position = new Vector3(0f, -0.5f, 0f);
                SceneManager.MoveGameObjectToScene(ground, Scene);

                Go = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(CarPrefab));
                SceneManager.MoveGameObjectToScene(Go, Scene);
                Go.transform.position = new Vector3(0f, 0.05f, 0f);
                foreach (var t in Go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 2;
                var vis = Go.GetComponent<CarVisuals>();
                var body = Go.AddComponent<BoxCollider>();
                body.center = new Vector3(0f, 0.36f, 0.1f);
                body.size = new Vector3(1.45f, 0.5f, 4.9f);
                Body = Go.AddComponent<Rigidbody>();
                Car = Go.AddComponent<CarController>();
                vis.Setup();
                Car.Setup();
                Car.Init(vis);
                Car.FitTyres(TyreCompound.Medium, 95f);
                SetAssists(Car, assist);
                for (int i = 0; i < 60; i++) Step(0f, 0f, 0f);
            }

            public void Step(float throttle, float brake, float steer)
            {
                Car.SetInputs(throttle, brake, steer);
                Car.Simulate(Dt);
                Physics.Simulate(Dt);
            }

            /// <summary>Holds the car at a speed going straight (gearbox settles on the way).</summary>
            public void Launch(float kmh)
            {
                for (int i = 0; i < 120; i++)
                {
                    Body.linearVelocity = Go.transform.forward * kmh / 3.6f;
                    Body.angularVelocity = Vector3.zero;
                    Step(0.2f, 0f, 0f);
                }
            }

            public void Dispose()
            {
                EditorSceneManager.ClosePreviewScene(Scene);
                UnityEngine.Physics.simulationMode = _prevMode;
            }
        }

        /// <summary>Same mapping as PlayerDriver.ApplySettings.</summary>
        public static void SetAssists(CarController car, int assist)
        {
            car.steeringAssist = assist == 0 ? 0.35f : assist == 1 ? 0.85f : 1f;
            car.stabilityAssist = assist == 0 ? 0f : assist == 1 ? 0.55f : 1f;
            car.tractionControl = assist;
            car.abs = assist > 0;
        }

        /// <summary>Steady corner: ramp full lock in, hold throttle; averages the last 1.5 s.</summary>
        public static string Corner(int assist, float kmh, float throttle, float seconds = 3f)
        {
            using var rig = new Rig(assist);
            rig.Launch(kmh);
            var fwd0 = rig.Go.transform.forward;
            float steer = 0f, yaw = 0f, slip = 0f, st = 0f, g = 0f;
            int n = 0, steps = Mathf.RoundToInt(seconds / Dt);
            for (int i = 0; i < steps; i++)
            {
                steer = Mathf.MoveTowards(steer, 1f, Dt * 3f);
                rig.Step(throttle, 0f, steer);
                if (i < steps / 2) continue;
                yaw += rig.Body.angularVelocity.y;
                slip += rig.Car.BodySlipDeg;
                st += rig.Car.SteerAngle;
                g += rig.Car.LateralG;
                n++;
            }
            yaw /= n;
            float heading = Vector3.SignedAngle(fwd0, rig.Go.transform.forward, Vector3.up);
            return $"yaw {yaw:F2} R {rig.Car.SpeedMs / Mathf.Max(0.01f, Mathf.Abs(yaw)):F0}m steer {st / n:F1} slip {slip / n:F1} latG {g / n:F2} v {rig.Car.SpeedKmh:F0} turned {heading:F0}";
        }
    }
}
