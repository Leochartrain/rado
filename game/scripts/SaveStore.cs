using System;
using Godot;
using Rado.Sim;

namespace Rado.Client;

/// <summary>Player settings (user://settings.cfg).</summary>
public sealed class Settings
{
    const string Path = "user://settings.cfg";
    public float Volume, SeaVolume, Mouse, Roll, Fov, Scale, Brightness, Bob;
    public int Quality; // 0 low, 1 medium, 2 high
    public bool Fullscreen, Vsync, ShowFps, InvertY, ShowGoals, Flashes, AutoScale, ThrowMark;

    /// <summary>Test runs use the original settings and never write the player's.</summary>
    public bool Frozen { get; init; }

    public Settings() => Reset();

    public void Reset()
    {
        (Volume, SeaVolume, Mouse, Roll, Fov, Scale, Brightness, Bob) = (0.8f, 0.8f, 1f, 0.35f, 75f, 1f, 1f, 0.7f);
        (Quality, Fullscreen, Vsync, ShowFps, InvertY, ShowGoals, Flashes, AutoScale, ThrowMark) = (1, true, true, false, false, true, true, true, true);
        Keys.Reset();
    }

    public static Settings Load()
    {
        var s = new Settings();
        var f = new ConfigFile();
        if (f.Load(Path) != Error.Ok) return s;
        float F(string k, float d, float min, float max) => Mathf.Clamp((float)f.GetValue("game", k, d), min, max);
        bool B(string k, bool d) => (bool)f.GetValue("game", k, d);
        s.Volume = F("volume", s.Volume, 0, 1);
        s.SeaVolume = F("sea_volume", s.SeaVolume, 0, 1);
        s.Mouse = F("mouse", s.Mouse, 0.2f, 3);
        s.Roll = F("roll", s.Roll, 0, 1);
        s.Fov = F("fov", s.Fov, 60, 100);
        s.Scale = F("scale", s.Scale, 0.5f, 1);
        s.Brightness = F("brightness", s.Brightness, 0.6f, 1.5f);
        s.Bob = F("bob", s.Bob, 0, 1);
        s.Quality = Mathf.Clamp((int)f.GetValue("game", "quality", s.Quality), 0, 2);
        (s.Fullscreen, s.Vsync, s.ShowFps, s.InvertY, s.ShowGoals, s.Flashes, s.AutoScale, s.ThrowMark) = (B("fullscreen", s.Fullscreen), B("vsync", s.Vsync), B("show_fps", s.ShowFps), B("invert_y", s.InvertY), B("show_goals", s.ShowGoals), B("flashes", s.Flashes), B("auto_scale", s.AutoScale), B("throw_mark", s.ThrowMark));
        Keys.Load(f);
        return s;
    }

    public void Save()
    {
        if (Frozen) return;
        var f = new ConfigFile();
        Keys.Save(f);
        foreach (var (k, v) in new (string, Variant)[]
        {
            ("volume", Volume), ("sea_volume", SeaVolume), ("mouse", Mouse), ("roll", Roll), ("fov", Fov), ("scale", Scale), ("brightness", Brightness), ("bob", Bob),
            ("quality", Quality), ("fullscreen", Fullscreen), ("vsync", Vsync), ("show_fps", ShowFps), ("invert_y", InvertY), ("show_goals", ShowGoals), ("flashes", Flashes), ("auto_scale", AutoScale), ("throw_mark", ThrowMark),
        }) f.SetValue("game", k, v);
        f.Save(Path);
    }
}

/// <summary>File side of the save. The previous save is kept as .bak, and an unreadable file is never overwritten.</summary>
public sealed class SaveStore(string path)
{
    readonly string _file = ProjectSettings.GlobalizePath(path);
    /// <summary>Set when a file could not be read and was put aside.</summary>
    public bool FoundBroken { get; private set; }

    public bool Write(World world)
    {
        try
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(_file)!);
            string tmp = _file + ".tmp";
            System.IO.File.WriteAllText(tmp, world.Save().ToJson());
            if (System.IO.File.Exists(_file)) System.IO.File.Replace(tmp, _file, _file + ".bak");
            else System.IO.File.Move(tmp, _file);
            return true;
        }
        catch (Exception e) when (e is System.IO.IOException or UnauthorizedAccessException)
        {
            GD.PushWarning("save failed: " + e.Message);
            return false;
        }
    }

    public World? Read()
    {
        foreach (var f in new[] { _file, _file + ".bak" })
        {
            if (!System.IO.File.Exists(f)) continue;
            try { return new World(SaveData.FromJson(System.IO.File.ReadAllText(f))); }
            catch (SaveException e)
            {
                GD.PushWarning($"{f}: {e.Message}");
                FoundBroken = true;
                System.IO.File.Move(f, $"{f}.illisible-{DateTime.Now:yyyyMMdd-HHmmss-fff}");
            }
        }
        return null;
    }

    /// <summary>Starting over keeps the old game next to the new one, as .ancienne.</summary>
    public void Archive()
    {
        if (System.IO.File.Exists(_file)) System.IO.File.Move(_file, _file + ".ancienne", true);
        if (System.IO.File.Exists(_file + ".bak")) System.IO.File.Delete(_file + ".bak");
    }
}
