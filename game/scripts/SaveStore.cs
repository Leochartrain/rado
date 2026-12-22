using System;
using Godot;
using Rado.Sim;

namespace Rado.Client;

/// <summary>Player settings (user://settings.cfg).</summary>
public sealed class Settings
{
    const string Path = "user://settings.cfg";
    public float Volume = 0.8f, Mouse = 1f, Roll = 0.35f;

    public static Settings Load()
    {
        var s = new Settings();
        var f = new ConfigFile();
        if (f.Load(Path) != Error.Ok) return s;
        s.Volume = Mathf.Clamp((float)f.GetValue("game", "volume", s.Volume), 0, 1);
        s.Mouse = Mathf.Clamp((float)f.GetValue("game", "mouse", s.Mouse), 0.2f, 3);
        s.Roll = Mathf.Clamp((float)f.GetValue("game", "roll", s.Roll), 0, 1);
        return s;
    }

    public void Save()
    {
        var f = new ConfigFile();
        f.SetValue("game", "volume", Volume);
        f.SetValue("game", "mouse", Mouse);
        f.SetValue("game", "roll", Roll);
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
