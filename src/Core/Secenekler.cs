using System.Collections.Generic;
using System.Linq;

namespace DeneyapOnar
{
    public sealed class Secenekler
    {
        public string Islem, Hedef;
        public bool Json, Zorla;

        public bool Yazan => Islem == "--onar" || (Islem == "--uzak-destek" && Hedef == "ac");

        public OnarimHedefi HedefSec() =>
            Hedef == "hepsi" ? OnarimHedefi.Tumu() : OnarimHedefi.Tek(Hedef);

        public static Secenekler Oku(string[] args)
        {
            if (args.Length == 0) return null;
            var s = new Secenekler { Islem = args[0], Hedef = args.ElementAtOrDefault(1) };
            switch (s.Islem)
            {
                case "--teshis":
                    s.Json = s.Hedef == "--json";
                    return args.Length == 1 || (args.Length == 2 && s.Json) ? s : null;
                case "--onar":
                    s.Zorla = args.Length == 3 && args[2] == "--zorla";
                    return (args.Length == 2 || s.Zorla) &&
                        new[] { "arduino-ide", "deneyap:esp32", "arduino:avr", "port", "hepsi", "CP210x", "CH340" }
                        .Contains(s.Hedef) ? s : null;
                case "--bildir":
                    return args.Length == 1 ? s : null;
                case "--uzak-destek":
                    return args.Length == 2 && new[] { "ac", "kapat", "durum" }.Contains(s.Hedef) ? s : null;
                default: return null;
            }
        }

        public static string Kimlik(IKontrol kontrol, string ad) =>
            kontrol is PortKontrol ? "port" : kontrol is IdeKontrol ? "arduino-ide" : ad;

        public static int Cikis(Secenekler s, IEnumerable<Durum> durumlar) =>
            s == null ? 2 : durumlar.Any(d => d != Durum.Tamam) ? 1 : 0;
    }
}
