// AudioOneShotPool.cs — fixed-size pool of 3D AudioSources for one-shot SFX. Zero allocation after Awake.
// When every voice is busy the oldest one is stolen (pass allowSteal:false to drop the new sound instead).
using UnityEngine;
using UnityEngine.Audio;

namespace FoilLab.SailingAudio
{
    public sealed class AudioOneShotPool : MonoBehaviour
    {
        [SerializeField, Min(1)] int capacity = 24;

        AudioSource[] _sources;
        float[] _startTime, _levels;
        float _gain = 1f;

        void Awake() => Build();

        void Build()
        {
            if (_sources != null) return;
            _sources = new AudioSource[capacity];
            _levels = new float[capacity];
            _startTime = new float[capacity];
            for (int i = 0; i < capacity; i++)
            {
                var go = new GameObject("OneShot_" + i);
                go.transform.SetParent(transform, false);
                var s = go.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.loop = false;
                s.dopplerLevel = 0f;                       // boat and listener move fast; doppler on short SFX sounds wrong
                s.rolloffMode = AudioRolloffMode.Logarithmic;
                _sources[i] = s;
            }
        }

        /// <summary>Plays <paramref name="clip"/> at a world position. Returns the source used (valid until reused), or null.</summary>
        public AudioSource Play(AudioClip clip, Vector3 position, float volume, float pitch, AudioMixerGroup group,
                                float spatialBlend = 1f, float minDistance = 2f, float maxDistance = 60f, bool allowSteal = true)
        {
            if (clip == null || volume <= 0.0005f) return null;
            Build();
            int idx = Acquire(allowSteal);
            if (idx < 0) return null;

            var s = _sources[idx];
            s.Stop();
            s.transform.position = position;
            s.clip = clip;
            _levels[idx] = Mathf.Clamp01(volume);
            s.volume = _levels[idx] * _gain;
            s.pitch = pitch;
            s.outputAudioMixerGroup = group;
            s.spatialBlend = spatialBlend;
            s.minDistance = minDistance;
            s.maxDistance = maxDistance;
            s.Play();
            _startTime[idx] = Time.unscaledTime;
            return s;
        }

        public void SetGain(float gain)
        {
            if (_gain == gain) return;
            _gain = gain;
            if (_sources == null) return;
            for (int i = 0; i < _sources.Length; i++)
            {
                var source = _sources[i];
                if (source == null || !source.isPlaying) continue;
                source.volume = _levels[i] * gain;
                if (gain == 0f) source.Stop();
            }
        }

        int Acquire(bool allowSteal)
        {
            int oldest = 0; float oldestT = float.MaxValue;
            for (int i = 0; i < _sources.Length; i++)
            {
                if (!_sources[i].isPlaying) return i;
                if (_startTime[i] < oldestT) { oldestT = _startTime[i]; oldest = i; }
            }
            return allowSteal ? oldest : -1;
        }

        /// <summary>Random clip that avoids repeating the previous pick. Allocation-free.</summary>
        public static AudioClip PickNoRepeat(AudioClip[] clips, ref int last)
        {
            if (clips == null || clips.Length == 0) return null;
            if (clips.Length == 1) { last = 0; return clips[0]; }
            int i = Random.Range(0, clips.Length - 1);
            if (i >= last && last >= 0) i++;
            last = i;
            return clips[i];
        }
    }
}
