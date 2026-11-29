using Attrition.Simulation;
using Unity.Mathematics;
using UnityEngine;
using Random = UnityEngine.Random;

namespace Attrition.Presentation
{
    /// <summary>
    /// 3D battle audio with a fixed voice budget. Every simulated shot is considered, but only the most important
    /// ones (loudness / distance) get a pooled AudioSource; the delay of sound travel (343 m/s) is respected so
    /// distant fire is heard after the flash. Occlusion uses the simulation's tactical map (low-pass when there is no
    /// line of sight), interiors switch the reverb, and distant combat (beyond 150 m) is folded into four
    /// directional ambience beds whose intensity follows the real event rate per direction.
    /// </summary>
    public sealed class BattleAudioDirector : MonoBehaviour
    {
        public AudioListener Listener;
        public WeaponDefinition[] Definitions = new WeaponDefinition[WeaponCatalog.Count];
        public AudioSource VoicePrefab;
        public int Voices = 24;
        public AudioClip[] NearMissCracks, BodyImpacts, SurfaceImpacts;
        public AudioClip DistantBattleLoop;
        [Header("Environment and nearby soldiers")]
        public AudioClip AmbienceLoop;                       // wind / nature bed (2D, follows settings volume)
        public PlayerFoley.SurfaceSteps[] Footsteps;          // soldiers' footsteps by surface (3D)
        public AudioClip[] DefaultFootsteps;
        public float FootstepRange = 28f;
        [Header("Mixer (optional)")]
        public UnityEngine.Audio.AudioMixerGroup OutputGroup, AmbienceGroup;
        public AudioSource BreathingSource;
        public AudioReverbFilter ListenerReverb;
        public float SpeedOfSound = 343f;

        BattleBridge _bridge;
        AudioSource[] _voices;
        AudioLowPassFilter[] _lowpass;
        float[] _voicePriority, _voiceEnd;
        readonly AudioSource[] _beds = new AudioSource[4];
        readonly float[] _bedIntensity = new float[4];

        public int ActiveVoices { get; private set; }

        public void Initialize(BattleBridge bridge)
        {
            _bridge = bridge;
            _voices = new AudioSource[Voices];
            _lowpass = new AudioLowPassFilter[Voices];
            _voicePriority = new float[Voices];
            _voiceEnd = new float[Voices];
            for (int i = 0; i < Voices; i++)
            {
                var src = VoicePrefab != null ? Instantiate(VoicePrefab, transform) : new GameObject("Voice" + i).AddComponent<AudioSource>();
                if (VoicePrefab == null) src.transform.SetParent(transform, false);
                src.playOnAwake = false;
                src.spatialBlend = 1f;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                src.minDistance = 4f; src.maxDistance = 900f;
                _voices[i] = src;
                _lowpass[i] = src.gameObject.GetComponent<AudioLowPassFilter>() ?? src.gameObject.AddComponent<AudioLowPassFilter>();
                if (OutputGroup != null) src.outputAudioMixerGroup = OutputGroup;
            }
            for (int b = 0; b < 4; b++)
            {
                var bed = new GameObject("BattleBed" + b).AddComponent<AudioSource>();
                bed.transform.SetParent(transform, false);
                bed.clip = DistantBattleLoop; bed.loop = true; bed.spatialBlend = 1f; bed.minDistance = 50f; bed.maxDistance = 2000f;
                bed.volume = 0f;
                if (AmbienceGroup != null) bed.outputAudioMixerGroup = AmbienceGroup;
                if (DistantBattleLoop != null) bed.Play();
                _beds[b] = bed;
            }
            bridge.OnEvent += OnEvent;
            if (AmbienceLoop != null)
            {
                _ambience = new GameObject("Ambience").AddComponent<AudioSource>();
                _ambience.transform.SetParent(transform, false);
                _ambience.clip = AmbienceLoop; _ambience.loop = true; _ambience.spatialBlend = 0f; _ambience.volume = 0f;
                if (AmbienceGroup != null) _ambience.outputAudioMixerGroup = AmbienceGroup;
                _ambience.Play();
            }
            _stride = new float[bridge.Session.World.SoldierCount];
        }

        AudioSource _ambience;
        float[] _stride;

        /// <summary>Footsteps of nearby soldiers (both teams): a cue for the player who listens before moving.
        /// Stride-based, surface-aware, low priority in the voice budget, quieter when crouched, none when prone.</summary>
        void NearbyFootsteps(float dt)
        {
            if (_stride == null || (Footsteps == null && DefaultFootsteps == null)) return;
            var view = _bridge.View; var lp = ListenerPos; var map = _bridge.Session.World.Map;
            float r2 = FootstepRange * FootstepRange;
            for (int i = 0; i < _stride.Length; i++)
            {
                if (i == view.PlayerSoldier) continue;
                var st = view.Current[i];
                if (st.Health >= HealthState.Incapacitated || st.Stance == Stance.Prone) continue;
                float dx = st.Position.x - lp.x, dz = st.Position.z - lp.z;
                if (dx * dx + dz * dz > r2) { _stride[i] = 0f; continue; }
                float speed = math.sqrt(st.Velocity.x * st.Velocity.x + st.Velocity.z * st.Velocity.z);
                if (speed < 0.3f) continue;
                _stride[i] += speed * dt;
                float stride = st.Stance == Stance.Crouched ? 0.6f : speed > 4.5f ? 1.05f : 0.78f;
                if (_stride[i] < stride) continue;
                _stride[i] = 0f;
                var p = new Vector3(st.Position.x, st.Position.y, st.Position.z);
                int idx = map.IndexOf(st.Position);
                var clips = DefaultFootsteps;
                if (idx >= 0 && Footsteps != null)
                {
                    var mat = map.Cells[idx].GroundMaterial;
                    foreach (var f in Footsteps) if (f != null && f.Material == mat && f.Clips != null && f.Clips.Length > 0) { clips = f.Clips; break; }
                }
                if (clips == null || clips.Length == 0) continue;
                float dist = Mathf.Sqrt(dx * dx + dz * dz);
                float loud = (st.Stance == Stance.Crouched ? 0.35f : Mathf.Lerp(0.55f, 1f, speed / 5.5f)) * 0.7f;
                PlayAt(clips[Random.Range(0, clips.Length)], p, 2f / Mathf.Max(dist, 1f), 0f, Occluded(p), loud);
            }
        }

        void OnDestroy() { if (_bridge != null) _bridge.OnEvent -= OnEvent; }

        Vector3 ListenerPos => Listener != null ? Listener.transform.position : Vector3.zero;

        void OnEvent(SimEvent e)
        {
            Vector3 pos = new Vector3(e.Position.x, e.Position.y, e.Position.z);
            float dist = Vector3.Distance(pos, ListenerPos);
            switch (e.Type)
            {
                case SimEventType.ShotFired:
                {
                    var def = e.Param < Definitions.Length ? Definitions[e.Param] : null;
                    var w = _bridge.Session.World.Weapons[e.Param];
                    if (e.A == _bridge.View.PlayerSoldier) break; // the player's own shots are played instantly by PlayerWeaponController
                    if (dist > 150f) { AddToBed(pos, w.SoundRadius / math.max(dist, 1f)); if (dist > w.SoundRadius) break; }
                    if (def == null) break;
                    var clips = dist > 150f && def.ShotFar != null && def.ShotFar.Length > 0 ? def.ShotFar : def.ShotNear;
                    if (clips == null || clips.Length == 0) break;
                    float priority = w.SoundRadius / math.max(dist, 5f);
                    PlayAt(clips[Random.Range(0, clips.Length)], pos, priority, dist / SpeedOfSound, Occluded(pos), 1f);
                    break;
                }
                case SimEventType.NearMiss:
                    if (e.A == _bridge.View.PlayerSoldier && NearMissCracks != null && NearMissCracks.Length > 0)
                        PlayAt(NearMissCracks[Random.Range(0, NearMissCracks.Length)], pos + Random.insideUnitSphere * 1.5f, 100f, 0f, false, 0.9f);
                    break;
                case SimEventType.SoldierHit:
                    if (dist < 60f && BodyImpacts != null && BodyImpacts.Length > 0)
                        PlayAt(BodyImpacts[Random.Range(0, BodyImpacts.Length)], pos, 30f / math.max(dist, 1f), dist / SpeedOfSound, Occluded(pos), 0.8f);
                    break;
                case SimEventType.BulletImpact:
                    if (dist < 40f && SurfaceImpacts != null && SurfaceImpacts.Length > 0)
                        PlayAt(SurfaceImpacts[Random.Range(0, SurfaceImpacts.Length)], pos, 10f / math.max(dist, 1f), dist / SpeedOfSound, false, 0.6f);
                    break;
            }
        }

        bool Occluded(Vector3 source)
        {
            var map = _bridge.Session.World.Map;
            var a = ListenerPos;
            return map.Visibility(new float3(a.x, a.y, a.z), new float3(source.x, source.y + 1.2f, source.z), 0f) <= 0f;
        }

        void PlayAt(AudioClip clip, Vector3 pos, float priority, float delay, bool occluded, float volume)
        {
            int slot = -1; float lowest = float.MaxValue;
            for (int i = 0; i < _voices.Length; i++)
            {
                if (Time.time >= _voiceEnd[i]) { slot = i; break; }
                if (_voicePriority[i] < lowest) { lowest = _voicePriority[i]; slot = i; }
            }
            if (slot < 0 || (Time.time < _voiceEnd[slot] && _voicePriority[slot] > priority)) return; // budget: drop the least important sound
            var src = _voices[slot];
            src.transform.position = pos;
            src.clip = clip;
            src.volume = volume * GameSettings.Current.EffectsVolume * GameSettings.Current.MasterVolume;
            _lowpass[slot].cutoffFrequency = occluded ? 1400f : 22000f;
            src.PlayDelayed(Mathf.Clamp(delay, 0f, 3f));
            _voicePriority[slot] = priority;
            _voiceEnd[slot] = Time.time + delay + clip.length;
        }

        void AddToBed(Vector3 pos, float weight)
        {
            Vector3 d = pos - ListenerPos;
            int quadrant = Mathf.Abs(d.x) > Mathf.Abs(d.z) ? (d.x > 0 ? 1 : 3) : (d.z > 0 ? 0 : 2);
            _bedIntensity[quadrant] += Mathf.Clamp(weight, 0.02f, 1f);
        }

        void Update()
        {
            if (_bridge == null) return;
            var lp = ListenerPos;
            for (int b = 0; b < 4; b++)
            {
                _bedIntensity[b] *= Mathf.Exp(-Time.deltaTime / 2.5f);
                Vector3 dir = b == 0 ? Vector3.forward : b == 1 ? Vector3.right : b == 2 ? Vector3.back : Vector3.left;
                _beds[b].transform.position = lp + dir * 250f;
                float target = Mathf.Clamp01(Mathf.Log10(1f + _bedIntensity[b] * 3f)) * GameSettings.Current.AmbienceVolume * GameSettings.Current.MasterVolume;
                _beds[b].volume = Mathf.MoveTowards(_beds[b].volume, target, Time.deltaTime * 0.5f);
            }
            NearbyFootsteps(Time.deltaTime);
            if (_ambience != null) _ambience.volume = Mathf.MoveTowards(_ambience.volume, 0.35f * GameSettings.Current.AmbienceVolume * GameSettings.Current.MasterVolume, Time.deltaTime * 0.3f);
            int active = 0;
            for (int i = 0; i < _voices.Length; i++) if (Time.time < _voiceEnd[i]) active++;
            ActiveVoices = active;

            var view = _bridge.View;
            if (BreathingSource != null && view.PlayerSoldier >= 0)
            {
                BreathingSource.volume = Mathf.Clamp01(view.PlayerStamina.Breath * 1.2f) * GameSettings.Current.VoiceVolume;
                BreathingSource.pitch = 0.9f + view.PlayerStamina.Breath * 0.35f;
            }
            if (ListenerReverb != null)
            {
                var map = _bridge.Session.World.Map;
                bool indoor = (map.FlagsAt(new float3(lp.x, lp.y, lp.z)) & CellFlags.Interior) != 0;
                ListenerReverb.reverbPreset = indoor ? AudioReverbPreset.Room : AudioReverbPreset.Plain;
            }
        }
    }
}
