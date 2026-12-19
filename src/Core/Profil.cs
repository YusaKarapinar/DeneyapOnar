using System;
using System.IO;

namespace DeneyapOnar
{
    public sealed class Profil
    {
        public string Ad { get; }
        public string Sid { get; }
        public string Kok { get; }
        public bool YoneticiyeDonuldu { get; }
        public string Yerel => Path.Combine(Kok, "AppData", "Local");
        public string Arduino15 => Path.Combine(Yerel, "Arduino15");
        public string IdeAyar => Path.Combine(Kok, "AppData", "Roaming", "arduino-ide");
        public string IdeKurulum => Path.Combine(Yerel, "Programs", "Arduino IDE");

        public Profil(string ad, string sid, string kok, bool yoneticiyeDonuldu = false)
        {
            Ad = ad;
            Sid = sid;
            Kok = kok;
            YoneticiyeDonuldu = yoneticiyeDonuldu;
        }

        public static Profil Sec(Profil konsol, Profil yonetici)
        {
            if (!string.IsNullOrWhiteSpace(konsol?.Ad) && !string.IsNullOrWhiteSpace(konsol.Sid)
                && !string.IsNullOrWhiteSpace(konsol.Kok) && Path.IsPathRooted(konsol.Kok))
                return konsol;
            if (string.IsNullOrWhiteSpace(yonetici.Kok) || !Path.IsPathRooted(yonetici.Kok))
                throw new InvalidOperationException("Konsol ve yönetici profilleri bulunamadı.");
            return new Profil(yonetici.Ad, yonetici.Sid, yonetici.Kok, true);
        }
    }
}
