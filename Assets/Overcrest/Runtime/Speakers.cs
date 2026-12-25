using System;
using Overcrest.Core;
using UnityEngine;

namespace Overcrest
{
    /// <summary>Plays what the core's sound mixer asks for: a set of loops that never stop, single hits, and music.</summary>
    internal sealed class Speakers
    {
        private const int Voices = 12;
        private const float Silence = 0.0005f, FadeSeconds = 1.5f;

        private readonly Transform _parent;
        private readonly Bag _bag;
        private readonly AudioSource[] _loops = new AudioSource[(int)Loop.Count];
        private readonly AudioClip[] _hits = new AudioClip[(int)Hit.Count];
        private readonly AudioSource[] _voices = new AudioSource[Voices];
        private readonly AudioSource _menuMusic, _raceMusic;

        private int _nextVoice, _ambience = -1;
        private float _race;

        public Speakers(Transform parent, Bag bag)
        {
            _bag = bag;
            _parent = bag.Child("Speakers", parent).transform;
            for (int i = 0; i < _loops.Length; i++)
            {
                var loop = (Loop)i;
                AudioClip clip = loop == Loop.Ambient ? null : Resources.Load<AudioClip>("Audio/Loop" + loop);
                _loops[i] = Source(loop.ToString(), clip, true);
            }
            for (int i = 0; i < _hits.Length; i++) _hits[i] = Resources.Load<AudioClip>("Audio/" + (Hit)i);
            for (int i = 0; i < Voices; i++) _voices[i] = Source("Voice " + (i + 1), null, false);
            _menuMusic = Source("Menu music", Resources.Load<AudioClip>("Audio/MusicMenu"), true);
            _raceMusic = Source("Race music", Resources.Load<AudioClip>("Audio/MusicRace"), true);
        }

        public void Play(Sound sound, float seconds)
        {
            if (sound.Ambience != _ambience)
            {
                _ambience = sound.Ambience;
                AudioSource ambient = _loops[(int)Loop.Ambient];
                ambient.clip = _ambience >= 0 ? Resources.Load<AudioClip>("Audio/Ambience" + _ambience) : null;
            }
            for (int i = 0; i < _loops.Length; i++) Set(_loops[i], sound.Volume[i], sound.Pitch[i]);
            foreach (Shot shot in sound.Shots) Play(shot);

            _race = Mathf.MoveTowards(_race, sound.RaceMusic ? 1 : 0, seconds / FadeSeconds);
            Set(_menuMusic, sound.Music * Mathf.Sqrt(1 - _race), 1);
            Set(_raceMusic, sound.Music * Mathf.Sqrt(_race), 1);
        }

        private void Play(Shot shot)
        {
            AudioClip clip = _hits[(int)shot.Sound];
            if (clip == null) return;
            AudioSource voice = _voices[_nextVoice];
            _nextVoice = (_nextVoice + 1) % Voices;
            voice.clip = clip;
            voice.volume = Mathf.Clamp01(shot.Volume);
            voice.pitch = shot.Pitch;
            voice.Play();
        }

        /// <summary>Silent loops are paused: they would only cost battery.</summary>
        private static void Set(AudioSource source, float volume, float pitch)
        {
            if (source.clip == null) return;
            source.volume = Mathf.Clamp01(volume);
            source.pitch = pitch;
            bool audible = volume > Silence;
            if (audible && !source.isPlaying) source.Play();
            else if (!audible && source.isPlaying) source.Pause();
        }

        private AudioSource Source(string name, AudioClip clip, bool loop)
        {
            var source = _bag.Child(name, _parent).AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            source.dopplerLevel = 0;
            source.bypassEffects = source.bypassListenerEffects = source.bypassReverbZones = true;
            source.clip = clip;
            source.loop = loop;
            source.volume = 0;
            source.priority = loop ? 40 : 100;
            return source;
        }
    }
}
