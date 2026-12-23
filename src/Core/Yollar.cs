using System;
using System.IO;
using System.Linq;

namespace KartOnar
{
    public static class Yollar
    {
        public static string Eskiz(Profil p) => Path.Combine(p.Kok, "Documents", "Arduino");
        public static string Yedek(string kok, DateTime zaman) =>
            Path.Combine(kok, "yedek", zaman.ToString("yyyyMMdd-HHmmss-fff", System.Globalization.CultureInfo.InvariantCulture));

        public static void BaglantiEngelle(string yol)
        {
            for (var ad = Path.GetFullPath(yol); ad != null; ad = Path.GetDirectoryName(ad))
            {
                try
                {
                    if ((File.GetAttributes(ad) & FileAttributes.ReparsePoint) != 0)
                        throw new InvalidDataException("Bağlantılı yol reddedildi: " + ad);
                }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
            }
        }

        public static string Yazilabilir(Profil p, string yol)
        {
            var tam = Path.GetFullPath(yol).TrimEnd(Path.DirectorySeparatorChar);
            var izinli = new[] { p.IdeAyar, Path.Combine(p.Kok, ".arduinoIDE"),
                Path.Combine(p.Yerel, "arduino"), p.Arduino15 };
            if (!izinli.Any(k => string.Equals(k, tam, StringComparison.OrdinalIgnoreCase) ||
                tam.StartsWith(k + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Profilde korunan yol: " + tam);
            BaglantiEngelle(tam);
            return tam;
        }

        private static string Deger(string yol) => "'" + yol.Replace("'", "''") + "'";
        /// <param name="index">Ek paket dizini. Yalnız kütüphane kurulacaksa null.</param>
        /// <param name="veri">arduino-cli'nin dizinlerini okuyacağı yer; null ise öğrencinin Arduino15 dizini.</param>
        public static string Yaml(Profil p, string index, bool offline, string veri = null)
        {
            return "directories:\n  data: " + Deger(veri ?? p.Arduino15) + "\n  user: " + Deger(Eskiz(p)) +
                "\n  downloads: " + Deger(Path.Combine(p.Arduino15, "staging")) +
                (index == null ? "\n" : "\nboard_manager:\n  additional_urls:\n    - " + Deger(index) + "\n") +
                (offline ? "network:\n  proxy: 'http://127.0.0.1:1'\n" : "");
        }
    }
}
