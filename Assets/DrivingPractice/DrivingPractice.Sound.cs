using UnityEngine;

namespace BCRoot
{
    // Background sound, mixed well under the beaver's voice (voice lines are about -17 dBFS):
    // - Engine (Resources/Sounds/Engine, a seamless loop): inside the car. Pitch and volume follow the speed, with a
    //   lift while speeding up and a dip while slowing down; a soft idle when stopped. Ducks while the beaver talks.
    //   About 22 dB under the voice at idle, 16 dB at 80 km/h. Lives on this scene's car, so a chained scene's engine
    //   takes over smoothly at the hand-over.
    // - School ambience (Resources/Sounds/SchoolAmbience, school zone only): children at the school grounds, quiet
    //   (about 20 dB under the voice). It follows the player along the school frontage, so it is even beside the
    //   school, then fades out with distance before and after it.
    // - Siren (Resources/Sounds/Siren): played by DrivingPractice.Ambulance.cs; fades out once the ambulance passes.
    public sealed partial class DrivingPractice
    {
        const float EngineIdleVolume = .2f, EngineCruiseVolume = .4f, EngineIdlePitch = .78f, EngineTopPitch = 1.45f;
        const float SchoolAmbienceVolume = .2f, SchoolFullWithin = 18f, SchoolSilentBeyond = 120f;

        AudioSource engine, schoolAmbience;
        float engineLevel, enginePitch, engineLastSpeed, sirenFadeVolume;
        int engineStartSample;
        bool sirenFading, sirenFromFile;

        void CreateSounds()
        {
            var clip = Resources.Load<AudioClip>("Sounds/Engine");
            if (clip)
            {
                engine = Loop(vehicle.gameObject, clip, 0f);
                engine.spatialBlend = 0f; // inside the car with the player
                engine.priority = 64;
                enginePitch = EngineIdlePitch;
                engineLevel = EngineIdleVolume;
                engineStartSample = Random.Range(0, clip.samples);
            }

            if (authoredScenario.Kind == Scenario.SchoolZone && Resources.Load<AudioClip>("Sounds/SchoolAmbience") is { } school)
            {
                var holder = new GameObject("School ambience");
                holder.transform.SetParent(transform, false);
                schoolAmbience = Loop(holder, school, SchoolAmbienceVolume);
                schoolAmbience.spatialBlend = 1f;
                schoolAmbience.rolloffMode = AudioRolloffMode.Linear; // reaches silence at the max distance
                schoolAmbience.minDistance = SchoolFullWithin;
                schoolAmbience.maxDistance = SchoolSilentBeyond;
                schoolAmbience.dopplerLevel = 0f;
            }

            // The recorded siren; the generated tone only if the recording is missing.
            var sirenClip = Resources.Load<AudioClip>("Sounds/Siren");
            sirenFromFile = sirenClip;
            siren = sirenClip ? sirenClip : Tone("Emergency siren", 1.4f, true);
        }

        static AudioSource Loop(GameObject host, AudioClip clip, float volume)
        {
            var source = host.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            source.playOnAwake = false;
            source.volume = volume;
            return source;
        }

        // Every frame, also while a card or the result is up. Only the scene being driven runs this, so a chained
        // scene waiting ahead stays silent (and its car is switched off, which stops a sound for good): the loops
        // start here.
        void UpdateSounds()
        {
            var dt = Time.unscaledDeltaTime;
            if (engine)
            {
                if (!engine.isPlaying)
                {
                    engine.Play();
                    engine.timeSamples = engineStartSample;
                }
                // Speeding up (km/h per second) adds load: a bit higher and louder; easing off drops it a little.
                var change = Time.deltaTime > 0f ? (speed - engineLastSpeed) / Time.deltaTime : 0f;
                engineLastSpeed = speed;
                var top = Speeds[^1];
                var load = Mathf.Clamp(change / 12f, -1f, 1f);
                var targetPitch = Mathf.Lerp(EngineIdlePitch, EngineTopPitch, speed / top) + .1f * load;
                var targetLevel = Mathf.Lerp(EngineIdleVolume, EngineCruiseVolume, speed / top) * (1f + .25f * Mathf.Max(load, 0f) - .12f * Mathf.Max(-load, 0f));
                if (voice && voice.isPlaying) targetLevel *= .65f; // the beaver is talking
                var follow = 1f - Mathf.Exp(-dt * 3f);
                enginePitch = Mathf.Lerp(enginePitch, targetPitch, follow);
                engineLevel = Mathf.Lerp(engineLevel, targetLevel, follow);
                engine.pitch = enginePitch;
                engine.volume = engineLevel;
            }

            if (schoolAmbience && SchoolSpec.zone is { } zone)
            {
                // A line of sound along the school frontage (right-hand side), level with the player within it.
                var along = Mathf.Clamp(distance, zone.from, zone.to);
                schoolAmbience.transform.position = new Vector3(14f, 1.5f, worldStart + along);
                if (!schoolAmbience.isPlaying) schoolAmbience.Play();
            }

            if (sirenFading && !voiceHeld) // the drive (and the ambulance driving off) waits while the menu is open or the phone upright
            {
                sirenFadeVolume = Mathf.MoveTowards(sirenFadeVolume, 0f, dt * .15f);
                speaker.volume = sirenFadeVolume;
                if (sirenFadeVolume <= 0f) StopSiren();
            }
        }

        // The ambulance has gone by: the siren fades into the distance instead of cutting off.
        void FadeOutSiren()
        {
            sirenFading = true;
            sirenFadeVolume = speaker.volume;
        }

        void StopSiren()
        {
            sirenFading = false;
            speaker.Stop();
            speaker.loop = false;
        }

        // Session hand-over: this scene's engine carries on from the previous one, at the same pitch, level and place
        // in the loop (saved by LeaveSessionSection before its car was switched off).
        void TakeSounds(DrivingPractice previous)
        {
            if (!engine || !previous.engine) return;
            enginePitch = previous.enginePitch;
            engineLevel = previous.engineLevel;
            engineLastSpeed = previous.engineLastSpeed;
            engine.pitch = enginePitch;
            engine.volume = engineLevel;
            engineStartSample = previous.engineStartSample % engine.clip.samples;
        }

        void DestroySounds()
        {
            if (siren && !sirenFromFile) Destroy(siren); // only the generated tone; never a loaded asset
        }
    }
}
