using System;
using Microsoft.Win32;

namespace BinaryRulezOneRing
{
    /// <summary>Kept in the registry, for this Windows user.</summary>
    internal sealed class Settings
    {
        public const string KeyPath = @"Software\BinaryRulezOneRing";

        public string Language = "auto";
        public bool AutoUpdate = true;
        /// <summary>The height chosen for the window, at 100 % scaling. 0: the usual one.</summary>
        public int WindowHeight;

        public static Settings Load()
        {
            var settings = new Settings();
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(KeyPath))
                {
                    if (key == null) return settings;
                    settings.Language = key.GetValue("Language") as string ?? settings.Language;
                    settings.AutoUpdate = !(key.GetValue("AutoUpdate") is int update) || update != 0;
                    settings.WindowHeight = key.GetValue("WindowHeight") as int? ?? 0;
                }
            }
            catch (Exception) { } // unreadable settings: keep the defaults
            return settings;
        }

        public void Save()
        {
            try
            {
                using (var key = Registry.CurrentUser.CreateSubKey(KeyPath))
                {
                    key.SetValue("Language", Language);
                    key.SetValue("AutoUpdate", AutoUpdate ? 1 : 0);
                    key.SetValue("WindowHeight", WindowHeight);
                }
            }
            catch (Exception) { } // not being able to save must never crash the app
        }

        public static void DeleteAll()
        {
            try { Registry.CurrentUser.DeleteSubKeyTree(KeyPath, false); }
            catch (Exception) { }
        }
    }
}
