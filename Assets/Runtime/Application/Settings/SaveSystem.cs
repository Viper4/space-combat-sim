using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

public static class SaveSystem
{
    private static readonly string _SAVE_FOLDER = Application.dataPath + "/SaveData/";
    private static readonly string _gameSettingsFile = "settings.dat";

    internal static string SettingsDirectoryOverride { get; set; }
    private static string SettingsDirectory => SettingsDirectoryOverride ?? Path.Combine(_SAVE_FOLDER, "Settings");
    private static string SettingsPath => Path.Combine(SettingsDirectory, _gameSettingsFile);

    public static readonly GameSettings defaultGameSettings = new GameSettings
    {
        rangedSettings = new List<RangedSetting>()
        {
            new()
            {
                name = "Sensitivity",
                value = 0.5f,
                min = 0.0f,
                max = 1.0f,
                integer = false
            }
            ,
            new()
            {
                name = "Field of View",
                value = 60f,
                min = 15f,
                max = 90f,
                integer = false
            }
            ,
            new()
            {
                name = "Target Frame Rate",
                value = 60f,
                min = 1f,
                max = 300f,
                integer = true
            }
            ,
            new()
            {
                name = "Master Volume",
                value = 1.0f,
                min = 0.0f,
                max = 1.0f,
                integer = false
            }
        },
        bindingOverridesJson = null,
    };

    public static void Init()
    {
        Directory.CreateDirectory(SettingsDirectory);
    }

    public static void SaveGameSettings(GameSettings fromSettings)
    {
        string json = JsonUtility.ToJson(fromSettings, prettyPrint: true);
        Debug.Log("Saved settings.");

        File.WriteAllText(SettingsPath, json);
    }

    public static GameSettings LoadGameSettings()
    {
        string path = SettingsPath;
        if (File.Exists(path))
        {
            string json = File.ReadAllText(path);

            if (!string.IsNullOrWhiteSpace(json))
            {
                Debug.Log("Loaded settings.");
                return JsonUtility.FromJson<GameSettings>(json);
            }
        }

        Debug.LogWarning("Could not find file, or file was empty '" + path + "', saving and loading defaults.");
        SaveGameSettings(defaultGameSettings);
        return defaultGameSettings;
    }

    public static void DeleteFile(string fullFileName)
    {
        if (File.Exists(_SAVE_FOLDER + fullFileName))
        {
            File.Delete(_SAVE_FOLDER + fullFileName);
        }
    }

    public static string LatestFileInSaveFolder(bool returnExtension, string fileExtension = "")
    {
        FileInfo latestFile = new DirectoryInfo(_SAVE_FOLDER).GetFiles("*" + fileExtension, SearchOption.AllDirectories).OrderByDescending(f => f.LastWriteTime).FirstOrDefault();

        if (latestFile != null)
        {
            if (returnExtension)
            {
                return latestFile.Name;
            }
            else
            {
                return Path.GetFileNameWithoutExtension(latestFile.Name);
            }
        }
        else
        {
            return null;
        }
    }

    public static IEnumerable<string> FilesInSaveFolder(bool returnExtension, string fileExtension = "")
    {
        if (returnExtension)
        {
            return Directory.EnumerateFiles(_SAVE_FOLDER, "*" + fileExtension, SearchOption.AllDirectories).Select(Path.GetFileName);
        }
        else
        {
            return Directory.EnumerateFiles(_SAVE_FOLDER, "*" + fileExtension, SearchOption.AllDirectories).Select(Path.GetFileNameWithoutExtension);
        }
    }
}
