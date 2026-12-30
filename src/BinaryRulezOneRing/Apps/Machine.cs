using System;
using System.Linq;
using System.Windows.Forms;
using Microsoft.Win32;
using static BinaryRulezOneRing.Texts;

namespace BinaryRulezOneRing.Apps
{
    /// <summary>The hardware some apps are made for.</summary>
    internal static class Machine
    {
        public static bool Has(string need)
        {
            try
            {
                switch (need)
                {
                    case "lenovo":
                        using (var bios = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS"))
                            return (bios?.GetValue("SystemManufacturer") as string ?? "").IndexOf("lenovo", StringComparison.OrdinalIgnoreCase) >= 0;
                    case "nvidia": return HasDevice("PCI", "VEN_10DE");
                    case "klim": return HasDevice("USB", "VID_260D");
                    case "battery": return (SystemInformation.PowerStatus.BatteryChargeStatus & BatteryChargeStatus.NoSystemBattery) == 0;
                    default: return true;
                }
            }
            catch (Exception) { return true; } // when in doubt, offer the app
        }

        /// <summary>Shown when it is missing.</summary>
        public static string MadeFor(string need)
        {
            switch (need)
            {
                case "lenovo": return T("Pour PC Lenovo", "For Lenovo PCs");
                case "nvidia": return T("Pour carte NVIDIA", "For NVIDIA cards");
                case "klim": return T("Souris non détectée", "Mouse not detected");
                case "battery": return T("Pour PC portable", "For laptops");
                default: return "";
            }
        }

        private static bool HasDevice(string bus, string prefix)
        {
            using (var key = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + bus))
                return key != null && key.GetSubKeyNames().Any(name => name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        }
    }
}
