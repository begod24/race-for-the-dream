using PitLaneDreams.Car;
using UnityEngine;

namespace PitLaneDreams.Render
{
    /// <summary>
    /// Per-car effects with soft procedural particles (<see cref="FxTextures"/>): tyre smoke (locking /
    /// wheelspin), rain mist and droplet rooster tails, glowing plank and contact sparks, rim sparks on a
    /// flat, carbon debris when a part breaks, grass / gravel dust, exhaust pops on lift-off and the blinking
    /// rear rain light (wet track or ERS harvesting). Particles are emitted by hand each frame from the car's
    /// telemetry; in edit mode <see cref="Step"/> also advances the systems (screenshot tools).
    /// </summary>
    public class CarFx : MonoBehaviour
    {
        CarController _car;
        CarVisuals _vis;
        Transform[] _wheels;
        ParticleSystem _smoke, _spray, _drops, _sparks, _debris, _dust, _pops;
        Renderer _rainLight;
        MaterialPropertyBlock _block;
        float _lastThrottle, _sparkAcc, _sprayAcc, _smokeAcc, _dustAcc;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        public bool LowDetail { get; set; }

        public void Init(CarController car, CarVisuals visuals)
        {
            _car = car;
            _vis = visuals;
            _wheels = visuals.wheels;
            _smoke = Make("Fx_Smoke", 600, FxTextures.Alpha, ParticleSystemRenderMode.Billboard, -0.02f);
            _spray = Make("Fx_Spray", 1400, FxTextures.Alpha, ParticleSystemRenderMode.Billboard, 0.08f);
            _drops = Make("Fx_Drops", 900, FxTextures.StreakAlpha, ParticleSystemRenderMode.Stretch, 1.1f);
            _sparks = Make("Fx_Sparks", 500, FxTextures.StreakAdditive, ParticleSystemRenderMode.Stretch, 1.6f);
            _debris = Make("Fx_Debris", 160, FxTextures.Chips, ParticleSystemRenderMode.Billboard, 1.4f);
            _dust = Make("Fx_Dust", 400, FxTextures.Alpha, ParticleSystemRenderMode.Billboard, 0.5f);
            _pops = Make("Fx_Pops", 80, FxTextures.Additive, ParticleSystemRenderMode.Billboard, 0f);

            // smoke / mist / dust billow out and fade; sparks and pops die small
            Grow(_smoke, 0.6f, 4.2f);
            Grow(_spray, 0.5f, 5f);
            Grow(_dust, 0.6f, 3f);
            Grow(_sparks, 1f, 0.3f);
            Grow(_pops, 1f, 0.4f);
            Fade(_smoke);
            Fade(_spray);
            Fade(_dust);
            Fade(_pops);
            Fade(_drops);
            var sr = _sparks.GetComponent<ParticleSystemRenderer>();
            sr.velocityScale = 0.03f;
            sr.lengthScale = 2f;
            var dr = _drops.GetComponent<ParticleSystemRenderer>();
            dr.velocityScale = 0.04f;
            dr.lengthScale = 1.5f;
            var smokeNoise = _smoke.noise;
            smokeNoise.enabled = true;
            smokeNoise.strength = 0.6f;
            smokeNoise.frequency = 0.4f;
            var mistNoise = _spray.noise;
            mistNoise.enabled = true;
            mistNoise.strength = 0.8f;
            mistNoise.frequency = 0.5f;
            // debris bounces off the track
            var col = _debris.collision;
            col.enabled = true;
            col.type = ParticleSystemCollisionType.World;
            col.mode = ParticleSystemCollisionMode.Collision3D;
            col.bounce = 0.35f;
            col.dampen = 0.4f;
            col.lifetimeLoss = 0f;
            col.collidesWith = ~(1 << 2);
            var rot = _debris.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-8f, 8f);

            car.OnContact += Contact;
            car.OnDamage += (part, added, level) => Debris(part, added);
            car.OnPuncture += w => Burst(_debris, WheelPos(w), 10, new Color(0.08f, 0.08f, 0.09f), 0.1f, 5f, 1.2f);
            BuildRainLight();
        }

        // ------------------------------------------------------------------ setup helpers
        ParticleSystem Make(string name, int max, Material mat, ParticleSystemRenderMode mode, float gravity)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.maxParticles = max;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = gravity;
            main.startSpeed = 0f;
            main.scalingMode = ParticleSystemScalingMode.Shape;
            var em = ps.emission;
            em.enabled = false;
            var shape = ps.shape;
            shape.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = mode;
            r.sharedMaterial = mat;
            r.sortMode = ParticleSystemSortMode.Distance;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.minParticleSize = 0f;
            r.maxParticleSize = 3f;
            ps.Play();
            return ps;
        }

        static void Grow(ParticleSystem ps, float from, float to)
        {
            var s = ps.sizeOverLifetime;
            s.enabled = true;
            s.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, from, 1f, to));
        }

        static void Fade(ParticleSystem ps)
        {
            var c = ps.colorOverLifetime;
            c.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.4f), new GradientAlphaKey(0f, 1f) });
            c.color = g;
        }

        void BuildRainLight()
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "Fx_RainLight";
            DestroyImmediate(go.GetComponent<Collider>());   // immediately: a deferred Destroy leaves a concave MeshCollider under the car's Rigidbody for a frame
            go.transform.SetParent(transform, false);
            go.transform.localPosition = new Vector3(0f, 0.47f, -2.43f);
            go.transform.localRotation = Quaternion.identity;          // the quad faces -Z: backwards, at the cars behind
            go.transform.localScale = new Vector3(0.12f, 0.07f, 1f);
            go.layer = 2;
            _rainLight = go.GetComponent<Renderer>();
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader) _rainLight.sharedMaterial = new Material(shader) { name = "Fx_RainLight" };
            _rainLight.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _block = new MaterialPropertyBlock();
        }

        // ------------------------------------------------------------------ per frame
        void LateUpdate() => Step(Time.deltaTime);

        public void Step(float dt)
        {
            if (!_car || dt <= 0f) return;
            var t = _car.transform;
            var vel = _car.GetComponent<Rigidbody>().linearVelocity;
            float speed = _car.SpeedKmh;
            float wet = _car.TrackWetness;
            float detail = LowDetail ? 0.4f : 1f;

            for (int i = 0; i < 4; i++)
            {
                if (_wheels == null || i >= _wheels.Length || !_wheels[i]) continue;
                var contact = WheelPos(i);
                int surface = _car.WheelSurface[i];
                float compression = _car.WheelCompression[i];
                bool onGround = compression > -0.01f && _car.Grounded;
                if (!onGround) continue;

                // tyre smoke: locking or spinning on a dry track
                float skid = _car.WheelSkid[i];
                if (skid > 0.05f && speed > 12f && surface == 0 && wet < 0.35f)
                {
                    _smokeAcc += dt * 90f * skid * detail;
                    while (_smokeAcc >= 1f)
                    {
                        _smokeAcc -= 1f;
                        Emit(_smoke, contact + Random.insideUnitSphere * 0.15f, vel * 0.3f + Vector3.up * 0.7f + Random.insideUnitSphere * 0.8f,
                             Random.Range(0.55f, 0.9f), Random.Range(1.3f, 2.4f), new Color(0.88f, 0.88f, 0.86f, Random.Range(0.22f, 0.38f)));
                    }
                }

                // rain: a rooster tail of droplets off each tyre and a soft wall of mist that hangs behind the car
                if (wet > 0.08f && speed > 30f)
                {
                    float k = wet * Mathf.InverseLerp(30f, 260f, speed) * (i >= 2 ? 1f : 0.4f);
                    _sprayAcc += dt * 260f * k * detail;
                    while (_sprayAcc >= 1f)
                    {
                        _sprayAcc -= 1f;
                        var back = -t.forward * Random.Range(1f, 6f) + t.up * Random.Range(0.6f, 2.6f) + t.right * Random.Range(-1.4f, 1.4f);
                        Emit(_spray, contact - t.forward * 0.4f + Random.insideUnitSphere * 0.2f, vel * 0.6f + back, Random.Range(0.45f, 0.8f), Random.Range(0.7f, 1.4f),
                             new Color(0.66f, 0.7f, 0.76f, Random.Range(0.04f, 0.08f) + 0.05f * wet));
                        if (Random.value < 0.6f)
                            Emit(_drops, contact - t.forward * 0.3f, vel * 0.75f - t.forward * Random.Range(2f, 6f) + t.up * Random.Range(2f, 5f) + t.right * Random.Range(-1f, 1f),
                                 Random.Range(0.025f, 0.05f), Random.Range(0.25f, 0.5f), new Color(0.85f, 0.9f, 0.95f, 0.5f));
                    }
                }

                // grass / gravel thrown up
                if (surface == 2 && speed > 15f)
                {
                    _dustAcc += dt * 50f * Mathf.InverseLerp(15f, 150f, speed) * detail;
                    while (_dustAcc >= 1f)
                    {
                        _dustAcc -= 1f;
                        var c = Random.value < 0.6f ? new Color(0.55f, 0.47f, 0.34f, 0.45f) : new Color(0.38f, 0.48f, 0.26f, 0.4f);
                        Emit(_dust, contact, vel * 0.35f + Vector3.up * Random.Range(1f, 2.6f) + Random.insideUnitSphere * 1.2f,
                             Random.Range(0.4f, 0.75f), Random.Range(0.8f, 1.6f), c);
                        if (Random.value < 0.4f)
                            Emit(_debris, contact, vel * 0.4f + Vector3.up * Random.Range(2f, 4f) + Random.insideUnitSphere * 2f,
                                 Random.Range(0.03f, 0.06f), Random.Range(0.5f, 0.9f), new Color(0.35f, 0.3f, 0.22f));
                    }
                }

                // a flat: the rim grinds the asphalt
                if (_car.Punctured[i] && speed > 20f && Random.value < dt * 40f)
                    Spark(contact, vel, 3);
            }

            // plank sparks: bottoming out at high speed and over the kerbs
            float avgComp = (_car.WheelCompression[0] + _car.WheelCompression[1] + _car.WheelCompression[2] + _car.WheelCompression[3]) * 0.25f;
            float scrape = speed > 200f ? Mathf.InverseLerp(0.032f, 0.05f, avgComp) : 0f;
            if (_car.OnKerb && speed > 140f) scrape = Mathf.Max(scrape, 0.5f);
            if (_car.FloorDamage > 0.3f && speed > 150f) scrape = Mathf.Max(scrape, 0.3f);
            _sparkAcc += dt * 90f * scrape * detail;
            if (_sparkAcc >= 1f)
            {
                int n = Mathf.FloorToInt(_sparkAcc);
                _sparkAcc -= n;
                Spark(t.TransformPoint(Random.Range(-0.3f, 0.3f), 0.02f, Random.Range(-1.6f, -0.6f)), vel, n);
            }

            // exhaust pops when the driver snaps off the throttle at high revs
            if (_lastThrottle > 0.8f && _car.ThrottleInput < 0.15f && _car.Rpm > 9500f && _car.Gear >= 1)
            {
                var ex = t.TransformPoint(0f, 0.55f, -2.25f);
                for (int k = 0; k < 4; k++)
                    Emit(_pops, ex + Random.insideUnitSphere * 0.05f, vel - t.forward * Random.Range(1f, 3f), Random.Range(0.25f, 0.45f), Random.Range(0.05f, 0.11f),
                         Color.Lerp(new Color(1f, 0.55f, 0.15f), new Color(0.6f, 0.75f, 1f), Random.value * 0.4f));
            }
            _lastThrottle = _car.ThrottleInput;

            // rear rain light: steady red in the wet, blinking while harvesting / low battery (2026 rules)
            if (_rainLight)
            {
                bool harvesting = _car.BrakeInput > 0.2f || (_car.ThrottleInput < 0.05f && speed > 60f) || _car.Ers == ErsMode.Harvest;
                bool blink = harvesting && Mathf.Repeat(Time.time, 0.25f) < 0.12f;
                bool on = wet > 0.15f || blink;
                _block.SetColor(BaseColor, on ? new Color(2.4f, 0.12f, 0.08f, 1f) : new Color(0.18f, 0.03f, 0.03f, 1f));
                _rainLight.SetPropertyBlock(_block);
            }

            if (!Application.isPlaying)
                foreach (var ps in new[] { _smoke, _spray, _drops, _sparks, _debris, _dust, _pops })
                    ps.Simulate(dt, true, false, false);
        }

        Vector3 WheelPos(int i)
        {
            var w = _wheels[i];
            float r = i < 2 ? _vis.wheelRadiusFront : _vis.wheelRadiusRear;
            return w.position - _car.transform.up * (r - 0.03f);
        }

        // ------------------------------------------------------------------ events
        void Contact(Vector3 point, float impulse)
        {
            if (impulse < 1200f) return;
            var vel = _car.GetComponent<Rigidbody>().linearVelocity;
            Spark(point, vel, Mathf.Clamp(Mathf.RoundToInt(impulse / 900f), 2, 40));
        }

        void Debris(DamagePart part, float added)
        {
            if (added < 0.05f) return;
            var t = _car.transform;
            Vector3 at = part switch
            {
                DamagePart.FrontWing => t.TransformPoint(0f, 0.2f, 2.5f),
                DamagePart.RearWing => t.TransformPoint(0f, 0.7f, -2.2f),
                DamagePart.Suspension => t.TransformPoint(0f, 0.3f, 1.7f),
                _ => t.TransformPoint(0f, 0.1f, 0f),
            };
            Burst(_debris, at, Mathf.Clamp(Mathf.RoundToInt(added * 70f), 5, 34), new Color(0.07f, 0.07f, 0.08f), 0.045f, 7f, 2.5f);
            // a few livery-coloured chips
            var rc = _car.GetComponent<Race.RaceCar>();
            if (rc) Burst(_debris, at, Mathf.Clamp(Mathf.RoundToInt(added * 24f), 2, 12), rc.teamColor, 0.05f, 6f, 2.5f);
            Spark(at, _car.GetComponent<Rigidbody>().linearVelocity, 12);
        }

        void Burst(ParticleSystem ps, Vector3 at, int n, Color c, float size, float speed, float life)
        {
            var vel = _car.GetComponent<Rigidbody>().linearVelocity;
            for (int k = 0; k < n; k++)
                Emit(ps, at + Random.insideUnitSphere * 0.3f, vel * 0.7f + (Random.insideUnitSphere + Vector3.up * 0.6f) * speed,
                     size * Random.Range(0.7f, 1.6f), life * Random.Range(0.6f, 1.2f), c);
        }

        void Spark(Vector3 at, Vector3 carVel, int n)
        {
            for (int k = 0; k < n; k++)
            {
                var v = carVel * Random.Range(0.55f, 0.9f) + new Vector3(Random.Range(-3f, 3f), Random.Range(0.5f, 4f), Random.Range(-3f, 3f));
                var c = Color.Lerp(new Color(1f, 0.85f, 0.4f), new Color(1f, 0.45f, 0.1f), Random.value);
                Emit(_sparks, at, v, Random.Range(0.03f, 0.06f), Random.Range(0.15f, 0.45f), c * 1.4f);
            }
        }

        static void Emit(ParticleSystem ps, Vector3 pos, Vector3 vel, float size, float life, Color c)
        {
            var p = new ParticleSystem.EmitParams
            {
                position = pos,
                velocity = vel,
                startSize = size,
                startLifetime = life,
                startColor = c,
                applyShapeToPosition = false,
            };
            ps.Emit(p, 1);
        }
    }
}
