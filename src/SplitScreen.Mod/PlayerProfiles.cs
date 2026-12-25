using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BepInEx;

namespace SplitScreenTimeAttack;

internal sealed class PlayerProfile
{
    public string Name;
    public int ColorIdx = -1;
    public int SoapboxIdx = -1;
    public int HatIdx = -1;
    public string ColorKey = "";
    public string SoapboxKey = "";
    public string HatKey = "";
}

/// <summary>
/// Crash-safe persistent store mapping each saved player name (e.g. OLLE, VERA)
/// to their exact cosmetic preset (Color, Soapbox/Kart, Hat) using BOTH unique cosmetic keys
/// (shelf + itemID + prefab name) AND list indices — because Zeepkist's itemID is only unique
/// within a single shelf, NOT globally across all cosmetics!
/// Stored at BepInEx/config/SplitScreenProfiles.txt.
/// </summary>
internal static class PlayerProfiles
{
    private const int MaxProfiles = 40;
    private static readonly List<PlayerProfile> Profiles = new();
    private static readonly object FileLock = new();
    private static bool _loaded;
    private static bool _dirty;
    private static float _nextFlushTime;

    private static string FilePath => Path.Combine(Paths.ConfigPath, "SplitScreenProfiles.txt");

    public static void EnsureLoaded(string legacyPresetCsv)
    {
        if (_loaded) return;
        _loaded = true;

        try
        {
            string path = FilePath;
            if (File.Exists(path))
            {
                string[] lines = File.ReadAllLines(path, Encoding.UTF8);
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i].Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    string[] parts = line.Split('|');
                    if (parts.Length < 1) continue;
                    string name = PlayerNamesModule.SanitizeName(parts[0]);
                    if (string.IsNullOrEmpty(name) || IsDefaultName(name)) continue;

                    int colorIdx = parts.Length > 1 && int.TryParse(parts[1], out int c) ? c : -1;
                    int soapIdx = parts.Length > 2 && int.TryParse(parts[2], out int s) ? s : -1;
                    int hatIdx = parts.Length > 3 && int.TryParse(parts[3], out int h) ? h : -1;
                    // Version 2 format appends exact unique keys in columns 4..6
                    string colorKey = parts.Length > 4 ? parts[4].Trim() : "";
                    string soapKey = parts.Length > 5 ? parts[5].Trim() : "";
                    string hatKey = parts.Length > 6 ? parts[6].Trim() : "";

                    UpsertInternal(name, colorIdx, soapIdx, hatIdx, colorKey, soapKey, hatKey, markDirty: false);
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.Log?.LogWarning($"[Profiles] Failed to load profiles: {ex.Message}");
        }

        if (!string.IsNullOrWhiteSpace(legacyPresetCsv))
        {
            string[] legacy = legacyPresetCsv.Split(',');
            bool imported = false;
            for (int i = 0; i < legacy.Length; i++)
            {
                string name = PlayerNamesModule.SanitizeName(legacy[i]);
                if (string.IsNullOrEmpty(name) || IsDefaultName(name)) continue;
                if (Find(name) == null)
                {
                    UpsertInternal(name, -1, -1, -1, "", "", "", markDirty: false);
                    imported = true;
                }
            }
            if (imported)
            {
                _dirty = true;
                FlushNow();
            }
        }

        Plugin.Log?.LogInfo($"[Profiles] Loaded {Profiles.Count} saved player profile(s)");
    }

    public static bool IsDefaultName(string name)
    {
        if (string.IsNullOrEmpty(name)) return true;
        return string.Equals(name, "Player 1", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "Player 2", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "Player 3", StringComparison.OrdinalIgnoreCase)
            || string.Equals(name, "Player 4", StringComparison.OrdinalIgnoreCase);
    }

    public static PlayerProfile Find(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        for (int i = 0; i < Profiles.Count; i++)
        {
            if (string.Equals(Profiles[i].Name, name, StringComparison.OrdinalIgnoreCase))
                return Profiles[i];
        }
        return null;
    }

    public static void GetCustomNames(List<string> dest)
    {
        dest.Clear();
        for (int i = 0; i < Profiles.Count; i++)
        {
            string pName = Profiles[i].Name;
            if (IsDefaultName(pName)) continue;
            bool exists = false;
            for (int j = 0; j < dest.Count; j++)
            {
                if (string.Equals(dest[j], pName, StringComparison.OrdinalIgnoreCase))
                {
                    exists = true;
                    break;
                }
            }
            if (!exists) dest.Add(pName);
        }
    }

    public static bool DeleteProfile(string rawName)
    {
        string name = PlayerNamesModule.SanitizeName(rawName);
        if (string.IsNullOrEmpty(name) || IsDefaultName(name)) return false;
        for (int i = Profiles.Count - 1; i >= 0; i--)
        {
            if (string.Equals(Profiles[i].Name, name, StringComparison.OrdinalIgnoreCase))
            {
                Profiles.RemoveAt(i);
                _dirty = true;
                FlushNow();
                Plugin.Log?.LogInfo($"[Profiles] Deleted profile '{name}'");
                return true;
            }
        }
        return false;
    }

    public static void SaveProfile(string rawName, int colorIdx, int soapboxIdx, int hatIdx,
        string colorKey, string soapboxKey, string hatKey, bool flushImmediately = false)
    {
        string name = PlayerNamesModule.SanitizeName(rawName);
        if (string.IsNullOrEmpty(name) || IsDefaultName(name)) return;

        bool changed = UpsertInternal(name, colorIdx, soapboxIdx, hatIdx, colorKey, soapboxKey, hatKey, markDirty: true);
        if (!changed && !_dirty) return;

        if (flushImmediately)
            FlushNow();
        else
            _nextFlushTime = UnityEngine.Time.unscaledTime + 0.5f;
    }

    public static void TickFlush()
    {
        if (_dirty && UnityEngine.Time.unscaledTime >= _nextFlushTime)
            FlushNow();
    }

    public static void FlushNow()
    {
        if (!_dirty) return;
        lock (FileLock)
        {
            try
            {
                string path = FilePath;
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);

                var sb = new StringBuilder();
                sb.AppendLine("# SplitScreen Time Attack player profiles (name|colorIdx|soapIdx|hatIdx|colorKey|soapKey|hatKey)");
                for (int i = 0; i < Profiles.Count; i++)
                {
                    PlayerProfile p = Profiles[i];
                    sb.Append(p.Name).Append('|')
                      .Append(p.ColorIdx).Append('|')
                      .Append(p.SoapboxIdx).Append('|')
                      .Append(p.HatIdx).Append('|')
                      .Append(CleanKey(p.ColorKey)).Append('|')
                      .Append(CleanKey(p.SoapboxKey)).Append('|')
                      .Append(CleanKey(p.HatKey)).AppendLine();
                }

                string tmp = path + ".tmp";
                File.WriteAllText(tmp, sb.ToString(), Encoding.UTF8);
                if (File.Exists(path))
                    File.Delete(path);
                File.Move(tmp, path);
                _dirty = false;
            }
            catch (Exception ex)
            {
                Plugin.Log?.LogWarning($"[Profiles] Failed to save profiles: {ex.Message}");
            }
        }
    }

    private static string CleanKey(string k)
    {
        if (string.IsNullOrEmpty(k)) return "";
        return k.Replace('|', '_').Replace('\r', ' ').Replace('\n', ' ').Trim();
    }

    private static bool UpsertInternal(string name, int colorIdx, int soapboxIdx, int hatIdx,
        string colorKey, string soapboxKey, string hatKey, bool markDirty)
    {
        colorKey = CleanKey(colorKey);
        soapboxKey = CleanKey(soapboxKey);
        hatKey = CleanKey(hatKey);

        PlayerProfile existing = Find(name);
        if (existing != null)
        {
            bool changed = existing.ColorIdx != colorIdx
                || existing.SoapboxIdx != soapboxIdx
                || existing.HatIdx != hatIdx
                || existing.ColorKey != colorKey
                || existing.SoapboxKey != soapboxKey
                || existing.HatKey != hatKey
                || !string.Equals(existing.Name, name, StringComparison.Ordinal);
            existing.Name = name;
            existing.ColorIdx = colorIdx;
            existing.SoapboxIdx = soapboxIdx;
            existing.HatIdx = hatIdx;
            existing.ColorKey = colorKey;
            existing.SoapboxKey = soapboxKey;
            existing.HatKey = hatKey;
            if (changed && markDirty) _dirty = true;
            return changed;
        }

        if (Profiles.Count >= MaxProfiles)
            Profiles.RemoveAt(0);

        Profiles.Add(new PlayerProfile
        {
            Name = name,
            ColorIdx = colorIdx,
            SoapboxIdx = soapboxIdx,
            HatIdx = hatIdx,
            ColorKey = colorKey,
            SoapboxKey = soapboxKey,
            HatKey = hatKey
        });
        if (markDirty) _dirty = true;
        return true;
    }
}
