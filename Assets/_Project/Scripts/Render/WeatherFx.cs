using System.Collections.Generic;
using PitLaneDreams.Race;
using UnityEngine;

namespace PitLaneDreams.Render
{
    /// <summary>
    /// Shows the session's weather. Sky: a runtime copy of the skybox greys and darkens with the cloud cover
    /// (ambient light follows), a deck of soft clouds over the circuit thickens and darkens before the rain
    /// arrives, the sun dims and the fog closes in. Rain: thin wind-slanted streaks around the camera, soft
    /// splashes on the asphalt, lightning in a storm. Track: the asphalt gets wetter and shinier (runtime copies
    /// of the asphalt materials). <see cref="Restore"/> puts the scene's render settings back.
    /// </summary>
    public class WeatherFx : MonoBehaviour
    {
        RaceSession _session;
        Camera _cam;
        ParticleSystem _rain, _splash, _clouds;
        Light _sun;
        float _sunBase, _fogEndBase, _fogEndOrig, _ambientBase, _nextBolt = 12f, _flash, _giCover = -1f, _cloudTimer;
        Color _fogBase;
        Material _skyOriginal, _sky;
        Color _skyTint, _skyGround;
        float _skyExposure, _skyAtmos;
        ParticleSystem.Particle[] _cloudBuf;
        readonly List<Material> _asphalt = new List<Material>();
        static readonly int Smoothness = Shader.PropertyToID("_Smoothness");
        static readonly int SkyTint = Shader.PropertyToID("_SkyTint");
        static readonly int GroundColor = Shader.PropertyToID("_GroundColor");
        static readonly int Exposure = Shader.PropertyToID("_Exposure");
        static readonly int Atmosphere = Shader.PropertyToID("_AtmosphereThickness");

        /// <summary>Wind for the rain streaks (m/s, world XZ).</summary>
        public Vector2 wind = new Vector2(2.5f, 1f);

        public int RainParticles => _rain ? _rain.particleCount : -1;

        public void Init(RaceSession session, Camera cam, Light sun = null)
        {
            _session = session;
            _cam = cam;
            _sun = sun ? sun : RenderSettings.sun ? RenderSettings.sun : FindFirstObjectByType<Light>();
            _sunBase = _sun ? _sun.intensity : 1f;
            _fogBase = RenderSettings.fogColor;
            _fogEndOrig = RenderSettings.fogEndDistance;
            _fogEndBase = Mathf.Max(_fogEndOrig, 1800f);
            _ambientBase = RenderSettings.ambientIntensity;

            // a runtime copy of the sky so the project's material stays untouched
            _skyOriginal = RenderSettings.skybox;
            if (_skyOriginal && _skyOriginal.HasProperty(SkyTint))
            {
                _sky = new Material(_skyOriginal) { name = _skyOriginal.name + " (weather)", hideFlags = HideFlags.DontSave };
                _skyTint = _sky.GetColor(SkyTint);
                _skyGround = _sky.HasProperty(GroundColor) ? _sky.GetColor(GroundColor) : Color.gray;
                _skyExposure = _sky.HasProperty(Exposure) ? _sky.GetFloat(Exposure) : 1.3f;
                _skyAtmos = _sky.HasProperty(Atmosphere) ? _sky.GetFloat(Atmosphere) : 1f;
                RenderSettings.skybox = _sky;
            }

            // runtime copies of the asphalt so the project materials stay untouched
            var copies = new Dictionary<Material, Material>();
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                var mats = r.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i];
                    if (!m || !m.name.Contains("Asphalt") || !m.HasProperty(Smoothness)) continue;
                    if (!copies.TryGetValue(m, out var copy))
                    {
                        copy = new Material(m) { name = m.name + " (wet)" };
                        copies[m] = copy;
                        _asphalt.Add(copy);
                    }
                    mats[i] = copy;
                    changed = true;
                }
                if (changed) r.sharedMaterials = mats;
            }

            _rain = MakeRain(out _);
            if (_rain) { _rain.transform.SetParent(transform, true); _rain.Play(); }   // re-parenting can stop a playing system
            BuildSplash();
            BuildClouds(cam ? cam.transform.position : Vector3.zero);
        }

        /// <summary>Thin rain streaks in a 40 m box (position it above the camera; set the emission rate).</summary>
        public static ParticleSystem MakeRain(out Material mat)
        {
            mat = FxTextures.StreakAlpha;
            var go = new GameObject("Rain");
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop();
            var main = ps.main;
            main.startLifetime = 0.75f;
            main.startSpeed = 0f;
            main.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.085f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.85f, 0.88f, 0.95f, 0.4f), new Color(0.95f, 0.97f, 1f, 0.65f));
            main.maxParticles = 7000;
            main.simulationSpace = ParticleSystemSimulationSpace.Local;   // the box rides with the camera (a car does 80 m/s)
            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(2.2f, 3.2f);
            vel.y = new ParticleSystem.MinMaxCurve(-24f, -19f);
            vel.z = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(40f, 1f, 40f);
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            var rend = go.GetComponent<ParticleSystemRenderer>();
            rend.renderMode = ParticleSystemRenderMode.Stretch;
            rend.velocityScale = 0.06f;
            rend.lengthScale = 1f;
            rend.sharedMaterial = mat;
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
            return ps;
        }

        void BuildSplash()
        {
            // splashes: soft little crowns popping on the asphalt around the camera
            var go = new GameObject("RainSplash");
            go.transform.SetParent(transform, false);
            _splash = go.AddComponent<ParticleSystem>();
            _splash.Stop();
            var sm = _splash.main;
            sm.startLifetime = new ParticleSystem.MinMaxCurve(0.1f, 0.2f);
            sm.startSpeed = new ParticleSystem.MinMaxCurve(0.4f, 1.2f);
            sm.startSize = new ParticleSystem.MinMaxCurve(0.05f, 0.11f);
            sm.startColor = new Color(0.85f, 0.9f, 0.96f, 0.35f);
            sm.gravityModifier = 0.6f;
            sm.maxParticles = 2500;
            sm.simulationSpace = ParticleSystemSimulationSpace.World;
            var ss = _splash.shape;
            ss.shapeType = ParticleSystemShapeType.Box;
            ss.scale = new Vector3(28f, 0.01f, 28f);
            ss.rotation = new Vector3(-90f, 0f, 0f);      // emit upwards
            var size = _splash.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 0.6f, 1f, 1.8f));
            var se = _splash.emission;
            se.rateOverTime = 0f;
            var sr = go.GetComponent<ParticleSystemRenderer>();
            sr.renderMode = ParticleSystemRenderMode.Billboard;
            sr.sharedMaterial = FxTextures.Alpha;
            sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _splash.Play();
        }

        void BuildClouds(Vector3 centre)
        {
            // a deck of big soft clouds over the circuit; their colour / opacity follow the cloud cover
            var go = new GameObject("CloudDeck");
            go.transform.SetParent(transform, false);
            _clouds = go.AddComponent<ParticleSystem>();
            _clouds.Stop();
            var m = _clouds.main;
            m.loop = false;
            m.playOnAwake = false;
            m.maxParticles = 280;
            m.startLifetime = 1e7f;
            m.startSpeed = 0f;
            m.simulationSpace = ParticleSystemSimulationSpace.World;
            var em = _clouds.emission;
            em.enabled = false;
            var sh = _clouds.shape;
            sh.enabled = false;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.renderMode = ParticleSystemRenderMode.Billboard;
            r.sharedMaterial = FxTextures.Clouds;
            r.maxParticleSize = 50f;
            r.minParticleSize = 0f;
            r.sortMode = ParticleSystemSortMode.Distance;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _clouds.Play();
            var rng = new System.Random(1234);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            for (int i = 0; i < 200; i++)
            {
                float ang = R(0f, Mathf.PI * 2f), rad = Mathf.Sqrt(R(0.02f, 1f)) * 2600f;
                var p = new ParticleSystem.EmitParams
                {
                    position = centre + new Vector3(Mathf.Cos(ang) * rad, R(240f, 520f), Mathf.Sin(ang) * rad),
                    startSize = R(380f, 950f),
                    startLifetime = 1e7f,
                    velocity = new Vector3(wind.x, 0f, wind.y) * 0.8f,
                    rotation = R(0f, 360f),
                    startColor = Color.white,
                    applyShapeToPosition = false,
                };
                _clouds.Emit(p, 1);
            }
            // low haze all round the horizon: it fills the gap under the deck when it's overcast
            for (int i = 0; i < 64; i++)
            {
                float ang = i / 64f * Mathf.PI * 2f + R(-0.05f, 0.05f), rad = R(1500f, 2600f);
                var p = new ParticleSystem.EmitParams
                {
                    position = centre + new Vector3(Mathf.Cos(ang) * rad, R(40f, 180f), Mathf.Sin(ang) * rad),
                    startSize = R(500f, 900f),
                    startLifetime = 1e7f,
                    rotation = R(0f, 360f),
                    startColor = Color.white,
                    applyShapeToPosition = false,
                };
                _clouds.Emit(p, 1);
            }
            _cloudBuf = new ParticleSystem.Particle[280];
        }

        void LateUpdate() => Step(Time.deltaTime);

        public void Step(float dt)
        {
            if (_session == null) return;
            float rain = _session.Rain;
            float cover = _session.CloudCover;
            float storm = Mathf.InverseLerp(0.5f, 1f, cover);

            // ---------------------------------------------------- light, fog, sky
            if (_sun) _sun.intensity = _sunBase * Mathf.Lerp(1f, 0.22f, storm) * Mathf.Lerp(1f, 0.85f, cover);
            RenderSettings.fogColor = Color.Lerp(_fogBase, new Color(0.36f, 0.39f, 0.43f), storm);
            RenderSettings.fogEndDistance = Mathf.Lerp(_fogEndBase, 520f, rain) * Mathf.Lerp(1f, 0.8f, storm);
            RenderSettings.ambientIntensity = _ambientBase * Mathf.Lerp(1f, 0.72f, storm);
            if (_sky)
            {
                // overcast: a grey, flat, dim sky (a thinner atmosphere keeps the horizon from going orange)
                _sky.SetColor(SkyTint, Color.Lerp(_skyTint, new Color(0.5f, 0.5f, 0.5f), storm));
                _sky.SetColor(GroundColor, Color.Lerp(_skyGround, new Color(0.25f, 0.26f, 0.28f), storm));
                _sky.SetFloat(Exposure, _skyExposure * Mathf.Lerp(1f, 0.38f, storm));
                _sky.SetFloat(Atmosphere, Mathf.Lerp(_skyAtmos, 0.45f, storm));
                if (Mathf.Abs(cover - _giCover) > 0.04f) { _giCover = cover; DynamicGI.UpdateEnvironment(); }
            }

            // a storm: the odd lightning flash (a double flicker of the sun and the ambient)
            if (rain > 0.75f)
            {
                _nextBolt -= dt;
                if (_nextBolt <= 0f) { _flash = 1f; _nextBolt = Random.Range(9f, 24f); }
            }
            if (_flash > 0f)
            {
                _flash -= dt * 3.2f;
                float f = _flash > 0.55f ? 1f : _flash > 0.4f ? 0.15f : Mathf.Max(0f, _flash) * 1.6f;
                if (_sun) _sun.intensity += f * 2.4f;
                RenderSettings.ambientIntensity += f * 1.2f;
                if (_sky) _sky.SetFloat(Exposure, _sky.GetFloat(Exposure) + f * 1.5f);
            }

            // ---------------------------------------------------- clouds (recoloured a few times a second)
            if (_clouds && (_cloudTimer -= dt) <= 0f)
            {
                _cloudTimer = 0.25f;
                int n = _clouds.GetParticles(_cloudBuf);
                var light = new Color(0.95f, 0.95f, 0.97f);
                var dark = new Color(0.3f, 0.32f, 0.36f);
                for (int i = 0; i < n; i++)
                {
                    // a share of the deck is always there, the rest fills in as the cover builds; the horizon
                    // haze (the last 64) only shows when it's properly overcast
                    float share = (i + 0.5f) / 200f;
                    float a = i >= 200 ? storm : Mathf.Clamp01((cover * 1.25f + 0.1f - share) * 3f);
                    var c = Color.Lerp(light, dark, storm * (0.75f + 0.25f * Mathf.Sin(i * 1.7f)));
                    c.a = a * Mathf.Lerp(0.55f, 0.95f, storm);
                    _cloudBuf[i].startColor = c;
                }
                _clouds.SetParticles(_cloudBuf, n);
            }

            // ---------------------------------------------------- wet track
            foreach (var m in _asphalt) m.SetFloat(Smoothness, Mathf.Lerp(0.15f, 0.78f, _session.Wetness));

            // ---------------------------------------------------- rain around the camera
            if (_rain && _cam)
            {
                var cp = _cam.transform.position;
                _rain.transform.position = cp + Vector3.up * 10f + _cam.transform.forward * 9f - new Vector3(wind.x, 0f, wind.y) * 0.4f;
                var e = _rain.emission;
                e.rateOverTime = rain * 6500f;
            }
            if (_splash && _cam)
            {
                var p = _cam.transform.position + _cam.transform.forward * 10f;
                float y = Physics.Raycast(p + Vector3.up * 20f, Vector3.down, out var hit, 60f, ~(1 << 2), QueryTriggerInteraction.Ignore) ? hit.point.y + 0.02f : p.y - 1.5f;
                _splash.transform.position = new Vector3(p.x, y, p.z);
                var se = _splash.emission;
                se.rateOverTime = rain * 2600f;
            }

            if (!Application.isPlaying)
            {
                if (_rain) _rain.Simulate(dt, true, false, false);
                if (_splash) _splash.Simulate(dt, true, false, false);
            }
        }

        /// <summary>Put the scene's sky, fog and ambient back (also on destroy).</summary>
        public void Restore()
        {
            if (_skyOriginal) RenderSettings.skybox = _skyOriginal;
            RenderSettings.fogColor = _fogBase;
            RenderSettings.fogEndDistance = _fogEndOrig;
            RenderSettings.ambientIntensity = _ambientBase;
            if (_sun) _sun.intensity = _sunBase;
            if (_sky) { DynamicGI.UpdateEnvironment(); _sky = null; }
        }

        void OnDestroy() => Restore();
    }
}
