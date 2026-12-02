using PitLaneDreams.Car;
using UnityEngine;

namespace PitLaneDreams.Audio
{
    /// <summary>
    /// Procedural sound for a car (no audio files needed): V6 turbo-hybrid firing harmonics from the RPM, an MGU-K
    /// whine under ERS deploy, turbo whistle, tyre scrub when sliding, wind at speed, and a gear-change cut.
    /// The player's car is 2D; other cars are 3D sources.
    /// </summary>
    [RequireComponent(typeof(AudioSource))]
    public class EngineAudio : MonoBehaviour
    {
        public bool isPlayer = true;
        [Range(0, 1)] public float volume = 0.55f;

        CarController _car;
        AudioSource _src;
        int _rate;
        // shared with the audio thread
        volatile float _rpm = 4000f, _load, _ers, _slip, _wind, _gain, _cut;
        double _phase1, _phase2, _phase3, _phaseErs, _phaseTurbo;
        uint _noise = 22222;
        float _lp1, _lp2, _bp, _smoothRpm = 4000f;

        public static float MasterVolume
        {
            get => PlayerPrefs.GetFloat("pld.volume", 0.8f);
            set => PlayerPrefs.SetFloat("pld.volume", Mathf.Clamp01(value));
        }

        void Start()
        {
            _car = GetComponent<CarController>();
            _src = GetComponent<AudioSource>();
            _rate = AudioSettings.outputSampleRate;
            _src.clip = AudioClip.Create("engine", _rate, 1, _rate, true, OnRead);
            _src.loop = true;
            _src.spatialBlend = isPlayer ? 0f : 1f;
            _src.rolloffMode = AudioRolloffMode.Logarithmic;
            _src.minDistance = 6f;
            _src.maxDistance = 400f;
            _src.dopplerLevel = isPlayer ? 0f : 0.6f;
            _src.Play();
            if (_car) _car.OnGearChanged += _ => _cut = 0.07f;
        }

        void Update()
        {
            if (!_car) return;
            _rpm = _car.Rpm;
            _load = _car.ThrottleInput * (_car.HoldBrake ? 0.6f : 1f);
            _ers = _car.ErsKw / Mathf.Max(1f, _car.ersPowerKw);
            _slip = Mathf.Clamp01((_car.MaxSlip - 0.9f) * 1.5f) * Mathf.InverseLerp(3f, 15f, _car.SpeedMs);
            _wind = Mathf.InverseLerp(10f, 95f, _car.SpeedMs);
            _gain = volume * MasterVolume * (Time.timeScale == 0f ? 0f : 1f);
            if (_cut > 0f) _cut -= Time.deltaTime;
        }

        float Noise()
        {
            _noise ^= _noise << 13;
            _noise ^= _noise >> 17;
            _noise ^= _noise << 5;
            return (_noise & 0xFFFF) / 32768f - 1f;
        }

        void OnRead(float[] data)
        {
            float rate = _rate > 0 ? _rate : 48000;
            float gain = _gain, load = _cut > 0f ? 0.05f : _load, ers = _ers, slip = _slip, wind = _wind;
            for (int n = 0; n < data.Length; n++)
            {
                _smoothRpm += (_rpm - _smoothRpm) * 0.0015f;
                double f0 = _smoothRpm / 60.0 * 3.0;                 // V6: three firing pulses per revolution
                _phase1 += f0 / rate;
                _phase2 += f0 * 0.5 / rate;
                _phase3 += f0 * 2.0 / rate;
                _phaseErs += (f0 * 4.1 + 300.0) / rate;
                _phaseTurbo += (2200.0 + _smoothRpm * 0.25) / rate;
                if (_phase1 > 1) _phase1 -= 1;
                if (_phase2 > 1) _phase2 -= 1;
                if (_phase3 > 1) _phase3 -= 1;
                if (_phaseErs > 1) _phaseErs -= 1;
                if (_phaseTurbo > 1) _phaseTurbo -= 1;
                const float tau = Mathf.PI * 2f;
                float saw = (float)(_phase1 * 2.0 - 1.0);
                float body = saw * 0.45f + Mathf.Sin((float)_phase2 * tau) * 0.35f + Mathf.Sin((float)_phase3 * tau) * 0.18f;
                body *= 0.35f + 0.65f * load;
                body = (float)System.Math.Tanh(body * (1.4f + load));            // a bit of growl
                // low-pass the raw engine so it doesn't fizz
                _lp1 += (body - _lp1) * 0.22f;
                float engine = _lp1 * 0.55f;
                float whine = Mathf.Sin((float)_phaseErs * tau) * 0.05f * ers;
                float turbo = Mathf.Sin((float)_phaseTurbo * tau) * 0.012f * load;
                float nz = Noise();
                _lp2 += (nz - _lp2) * 0.04f;                                       // wind: dark noise
                _bp += (nz - _bp) * 0.35f;                                         // scrub: brighter noise
                float scrub = (_bp - _lp2) * 0.22f * slip;
                float air = _lp2 * 0.5f * wind * wind;
                data[n] = (engine + whine + turbo + scrub + air) * gain;
            }
        }
    }
}
