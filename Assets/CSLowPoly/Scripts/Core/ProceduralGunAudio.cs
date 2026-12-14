using UnityEngine;

namespace CSLowPoly
{
    /// <summary>
    /// Pre-synthesizes punchy procedural SFX clips once on Awake (zero allocations during combat).
    /// </summary>
    public class ProceduralGunAudio : MonoBehaviour
    {
        public static ProceduralGunAudio Instance { get; private set; }

        private const int SampleRate = 22050;

        private AudioSource _uiSource;
        private AudioSource[] _worldSourcePool;
        private int _worldPoolCursor;

        private AudioClip[] _weaponClips;
        private AudioClip _reloadClip;
        private AudioClip _scopeClip;
        private AudioClip _hitMarkerClip;
        private AudioClip _headshotClip;
        private AudioClip _emptyClickClip;
        private AudioClip _knifeSwingClip;
        private AudioClip _knifeHitClip;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            _uiSource = gameObject.AddComponent<AudioSource>();
            _uiSource.spatialBlend = 0f;
            _uiSource.playOnAwake = false;

            const int poolSize = 12;
            _worldSourcePool = new AudioSource[poolSize];
            for (int i = 0; i < poolSize; i++)
            {
                var child = new GameObject($"AudioPool_{i}");
                child.transform.SetParent(transform, false);
                var src = child.AddComponent<AudioSource>();
                src.spatialBlend = 1f;
                src.minDistance = 4f;
                src.maxDistance = 45f;
                src.rolloffMode = AudioRolloffMode.Linear;
                src.playOnAwake = false;
                _worldSourcePool[i] = src;
            }

            // Pre-bake 4 distinct CS 1.6 style gunshots: 0=USP, 1=MP5, 2=AK47, 3=AWP
            _weaponClips = new AudioClip[4];
            _weaponClips[0] = CreateGunshotClip("SFX_USP",  240f, 0.12f, 0.45f, 11);
            _weaponClips[1] = CreateGunshotClip("SFX_MP5",  195f, 0.11f, 0.55f, 23);
            _weaponClips[2] = CreateGunshotClip("SFX_AK47", 128f, 0.22f, 0.85f, 37);
            _weaponClips[3] = CreateGunshotClip("SFX_AWP",   72f, 0.42f, 1.00f, 59);

            _reloadClip     = CreateToneClip("SFX_Reload",    520f, 0.09f, 0.28f, true);
            _scopeClip      = CreateToneClip("SFX_Scope",     980f, 0.045f, 0.22f, false);
            _hitMarkerClip  = CreateToneClip("SFX_HitMarker", 1550f, 0.04f, 0.35f, false);
            _headshotClip   = CreateHeadshotClip("SFX_Headshot");
            _emptyClickClip = CreateToneClip("SFX_Empty",     680f, 0.03f, 0.20f, false);
            _knifeSwingClip = CreateKnifeWhooshClip("SFX_KnifeSwing");
            _knifeHitClip   = CreateGunshotClip("SFX_KnifeHit", 160f, 0.14f, 0.72f, 91);
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void PlayWeaponShot(int slotIndex, Vector3 worldPos, bool isLocal, float volume = 0.7f)
        {
            if (_weaponClips == null || _weaponClips.Length == 0) return;
            int idx = Mathf.Clamp(slotIndex, 0, _weaponClips.Length - 1);
            AudioClip clip = _weaponClips[idx];

            if (isLocal)
            {
                _uiSource.pitch = Random.Range(0.96f, 1.04f);
                _uiSource.PlayOneShot(clip, volume);
                return;
            }

            AudioSource src = _worldSourcePool[_worldPoolCursor];
            _worldPoolCursor = (_worldPoolCursor + 1) % _worldSourcePool.Length;
            src.transform.position = worldPos;
            src.pitch = Random.Range(0.95f, 1.05f);
            src.PlayOneShot(clip, volume);
        }

        public void PlayReload()     => _uiSource.PlayOneShot(_reloadClip, 0.5f);
        public void PlayScope()      => _uiSource.PlayOneShot(_scopeClip, 0.45f);
        public void PlayEmptyClick() => _uiSource.PlayOneShot(_emptyClickClip, 0.4f);

        public void PlayKnifeSwing(Vector3 worldPos, bool isLocal, bool heavy)
        {
            float p = heavy ? 0.78f : 1.12f;
            if (isLocal)
            {
                _uiSource.pitch = p;
                _uiSource.PlayOneShot(_knifeSwingClip, 0.55f);
                return;
            }
            AudioSource src = _worldSourcePool[_worldPoolCursor];
            _worldPoolCursor = (_worldPoolCursor + 1) % _worldSourcePool.Length;
            src.transform.position = worldPos;
            src.pitch = p;
            src.PlayOneShot(_knifeSwingClip, 0.5f);
        }

        public void PlayKnifeHit(Vector3 worldPos, bool isLocal)
        {
            if (isLocal)
            {
                _uiSource.pitch = 1.0f;
                _uiSource.PlayOneShot(_knifeHitClip, 0.65f);
                return;
            }
            AudioSource src = _worldSourcePool[_worldPoolCursor];
            _worldPoolCursor = (_worldPoolCursor + 1) % _worldSourcePool.Length;
            src.transform.position = worldPos;
            src.pitch = 1.0f;
            src.PlayOneShot(_knifeHitClip, 0.6f);
        }

        public void PlayHitConfirm(bool isHeadshot)
        {
            _uiSource.pitch = 1f;
            _uiSource.PlayOneShot(isHeadshot ? _headshotClip : _hitMarkerClip, isHeadshot ? 0.7f : 0.45f);
        }

        private static AudioClip CreateGunshotClip(string clipName, float baseFreq, float duration, float punch, int seed)
        {
            int samples = Mathf.Max(256, Mathf.RoundToInt(SampleRate * duration));
            float[] data = new float[samples];
            var rng = new System.Random(seed);
            float lowpass = 0f;

            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Exp(-t * (5.5f / duration));
                float rawNoise = (float)(rng.NextDouble() * 2.0 - 1.0);
                lowpass = Mathf.Lerp(lowpass, rawNoise, 0.35f + 0.45f * env);
                float body = Mathf.Sin(2f * Mathf.PI * (baseFreq * (1f + 1.8f * env)) * t) * Mathf.Exp(-t * 28f);
                float crack = rawNoise * Mathf.Exp(-t * 45f) * 0.8f;
                float sample = (lowpass * 0.65f + body * punch + crack) * env;
                data[i] = Mathf.Clamp(sample, -1f, 1f);
            }

            var clip = AudioClip.Create(clipName, samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateToneClip(string clipName, float freq, float duration, float gain, bool doubleClick)
        {
            int samples = Mathf.Max(128, Mathf.RoundToInt(SampleRate * duration));
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Exp(-t * (8f / duration));
                if (doubleClick && t > duration * 0.45f && t < duration * 0.55f)
                {
                    env = 0.9f;
                }
                data[i] = Mathf.Sin(2f * Mathf.PI * freq * t) * env * gain;
            }
            var clip = AudioClip.Create(clipName, samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateHeadshotClip(string clipName)
        {
            const float duration = 0.14f;
            int samples = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)SampleRate;
                float env = Mathf.Exp(-t * 24f);
                // Crisp CS helmet "dink" dual metallic harmonics
                float s = Mathf.Sin(2f * Mathf.PI * 1950f * t) * 0.55f
                        + Mathf.Sin(2f * Mathf.PI * 3120f * t) * 0.45f;
                data[i] = Mathf.Clamp(s * env, -1f, 1f);
            }
            var clip = AudioClip.Create(clipName, samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip CreateKnifeWhooshClip(string clipName)
        {
            const float duration = 0.16f;
            int samples = Mathf.RoundToInt(SampleRate * duration);
            float[] data = new float[samples];
            var rng = new System.Random(77);
            float lp = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = i / (float)samples;
                float env = Mathf.Sin(t * Mathf.PI);
                float n = (float)(rng.NextDouble() * 2.0 - 1.0);
                lp = Mathf.Lerp(lp, n, 0.14f + 0.25f * env);
                data[i] = Mathf.Clamp(lp * env * 0.9f, -1f, 1f);
            }
            var clip = AudioClip.Create(clipName, samples, 1, SampleRate, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
