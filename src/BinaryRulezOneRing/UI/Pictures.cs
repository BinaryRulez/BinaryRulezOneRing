using System;
using System.Collections.Generic;
using System.Drawing;
using BinaryRulezOneRing.Apps;

namespace BinaryRulezOneRing.UI
{
    /// <summary>The pictures inside the exe.</summary>
    internal static class Pictures
    {
        private static readonly Dictionary<string, Image> Icons = new Dictionary<string, Image>();

        public static readonly Image Ring = Load("ring.png");

        /// <summary>The icon of an app: from this exe, else from the installed one, else null.</summary>
        public static Image Of(AppState state)
        {
            if (Icons.TryGetValue(state.App.Id, out var icon)) return icon;
            icon = Load("apps." + state.App.Id + ".png");
            if (icon == null)
            {
                if (state.Installed == null) return null;
                try { using (var own = Icon.ExtractAssociatedIcon(state.App.InstalledExe)) icon = own.ToBitmap(); }
                catch (Exception) { return null; }
            }
            return Icons[state.App.Id] = icon;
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
