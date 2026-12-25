using System;
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using FMOD;
using FMODUnity;
using UnityEngine;

namespace SplitScreenTimeAttack;

/// <summary>
/// Plays BepInEx/plugins/SplitScreenAudio/finalround.wav (or .mp3) directly through Zeepkist's
/// FMOD CoreSystem — because Zeepkist has Unity's built-in AudioManager disabled (m_DisableAudio = true)!
/// </summary>
internal static class FinalRoundAudioModule
{
    private static ConfigEntry<bool> _enabledConfig;
    private static ConfigEntry<float> _volumeConfig;

    private static Sound _sound;
    private static Channel _channel;
    private static bool _loaded;
    private static float _lengthSec;
    private static string _loadedName;
    private static bool _wasPausedByMenu;

    private static string AudioDir => Path.Combine(Paths.PluginPath, "SplitScreenAudio");
    private static string WavPath => Path.Combine(AudioDir, "finalround.wav");
    private static string OggPath => Path.Combine(AudioDir, "finalround.ogg");
    private static string Mp3Path => Path.Combine(AudioDir, "finalround.mp3");

    public static void Init(MonoBehaviour runner, ConfigFile config)
    {
        _enabledConfig = config.Bind("Audio", "FinalRoundSoundEnabled", true, "Play finalround sound when FINAL RUN! overtime begins.");
        _volumeConfig = config.Bind("Audio", "FinalRoundVolume", 1.0f, "Volume (0.0 - 1.0) for the final round sound.");
        TryLoadSound();
    }

    private static string FindAudioFile()
    {
        if (File.Exists(WavPath)) return WavPath;
        if (File.Exists(OggPath)) return OggPath;
        if (File.Exists(Mp3Path)) return Mp3Path;
        return null;
    }

    private static bool TryLoadSound()
    {
        if (_loaded && _sound.hasHandle())
            return true;

        string path = FindAudioFile();
        if (string.IsNullOrEmpty(path))
        {
            Plugin.Log?.LogInfo($"[Audio] No finalround audio found in {AudioDir}");
            return false;
        }

        try
        {
            FMOD.System core = RuntimeManager.CoreSystem;
            if (!core.hasHandle())
            {
                Plugin.Log?.LogInfo("[Audio] FMOD CoreSystem not ready yet; will load on first play.");
                return false;
            }

            RESULT res = core.createSound(path, MODE._2D | MODE.CREATESAMPLE | MODE.LOOP_OFF, out Sound snd);
            if (res != RESULT.OK || !snd.hasHandle())
            {
                Plugin.Log?.LogWarning($"[Audio] FMOD createSound failed for {Path.GetFileName(path)}: {res}");
                return false;
            }

            snd.getLength(out uint lenMs, TIMEUNIT.MS);
            _sound = snd;
            _lengthSec = lenMs / 1000f;
            _loadedName = Path.GetFileName(path);
            _loaded = true;
            Plugin.Log?.LogInfo($"[Audio] FMOD loaded {_loadedName} ({_lengthSec:F2}s)");
            return true;
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogWarning($"[Audio] FMOD load exception: {ex.Message}");
            return false;
        }
    }

    public static void Play()
    {
        if (_enabledConfig != null && !_enabledConfig.Value) return;
        if (!TryLoadSound()) return;

        try
        {
            Stop();
            FMOD.System core = RuntimeManager.CoreSystem;
            if (!core.hasHandle()) return;

            RESULT res = core.playSound(_sound, default, true, out Channel ch);
            if (res != RESULT.OK || !ch.hasHandle())
            {
                Plugin.Log?.LogWarning($"[Audio] FMOD playSound failed: {res}");
                return;
            }

            float vol = Mathf.Clamp01(_volumeConfig != null ? _volumeConfig.Value : 1.0f);
            ch.setVolume(vol);
            ch.setPaused(false);
            _channel = ch;
            _wasPausedByMenu = false;
            Plugin.Log?.LogInfo($"[Audio] FMOD playing {_loadedName} ({_lengthSec:F2}s, vol={vol:F2})!");
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogWarning($"[Audio] FMOD play exception: {ex.Message}");
        }
    }

    public static void Stop()
    {
        _wasPausedByMenu = false;
        try
        {
            if (_channel.hasHandle())
            {
                _channel.isPlaying(out bool playing);
                if (playing) _channel.stop();
                _channel = default;
            }
        }
        catch { }
    }

    public static void SetPaused(bool paused)
    {
        try
        {
            if (!_channel.hasHandle()) return;
            _channel.isPlaying(out bool playing);
            if (!playing) return;

            if (paused && !_wasPausedByMenu)
            {
                _channel.setPaused(true);
                _wasPausedByMenu = true;
            }
            else if (!paused && _wasPausedByMenu)
            {
                _channel.setPaused(false);
                _wasPausedByMenu = false;
            }
        }
        catch { }
    }
}
