using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Drawing;
using System.IO;
using BinaryRulezOneRing.Apps;

namespace BinaryRulezOneRing.UI
{
    /// <summary>The pictures inside the exe.</summary>
    internal static class Pictures
    {
        private static readonly Dictionary<string, Image> Icons = new Dictionary<string, Image>();

        /// <summary>The icons that were not known when this exe was made. Null: there is none.</summary>
        private static readonly ConcurrentDictionary<string, byte[]> Fetched = new ConcurrentDictionary<string, byte[]>();

        public static readonly Image Ring = Load("ring.png");

        /// <summary>The icon of an app: from this exe, else from the installed one, else null.</summary>
        public static Image Of(AppState state)
        {
            if (Icons.TryGetValue(state.App.Id, out var icon)) return icon;
            icon = Load("apps." + state.App.Id + ".png");
            if (icon == null && Fetched.TryGetValue(state.App.Id, out var bytes) && bytes != null)
            {
                try { icon = Image.FromStream(new MemoryStream(bytes)); } // the stream stays open too
                catch (ArgumentException) { } // not a picture
            }
            if (icon == null)
            {
                if (state.Installed == null) return null;
                try { using (var own = Icon.ExtractAssociatedIcon(state.App.InstalledExe)) icon = own.ToBitmap(); }
                catch (Exception) { return null; }
            }
            return Icons[state.App.Id] = icon;
        }

        /// <summary>Downloads the icon of an app that this exe does not have. Slow: not on the thread of the window.</summary>
        public static void Fetch(AppEntry app)
        {
            if (Fetched.ContainsKey(app.Id) || typeof(Pictures).Assembly.GetManifestResourceInfo("apps." + app.Id + ".png") != null) return;
            const string Root = "https://raw.githubusercontent.com/" + AppInfo.RepositoryOwner + "/";
            foreach (string place in new[] { AppInfo.RepositoryName + "/main/assets/apps/" + app.Id + ".png", app.Id + "/HEAD/assets/icon.png", app.Id + "/HEAD/docs/icon.png" })
            {
                try
                {
                    Fetched[app.Id] = Web.GetBytes(Root + place);
                    return;
                }
                catch (Exception ex) when (Web.IsNotFound(ex)) { }
                catch (Exception) { return; } // to be tried again next time
            }
            Fetched[app.Id] = null;
        }

        public static Icon RingIcon(int size)
        {
            using (var stream = typeof(Pictures).Assembly.GetManifestResourceStream("ring.ico")) return new Icon(stream, size, size);
        }

        private static Image Load(string name)
        {
            var stream = typeof(Pictures).Assembly.GetManifestResourceStream(name); // stays open: GDI+ reads it later
            return stream == null ? null : Image.FromStream(stream);
        }
    }
}
