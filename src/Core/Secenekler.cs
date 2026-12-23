using System.Collections.Generic;
using System.Linq;

namespace KartOnar
{
    public sealed class Secenekler
    {
        public string Islem, Hedef, Protokol = "auto";
        public bool Json, Zorla, Kontrol, OnSurum;

        public bool Yazan => (Islem == "--guncelle" && !Kontrol) ||
            Islem == "--onar" || Islem == "--kart-dene" || (Islem == "--uzak-destek" && Hedef == "ac");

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
                    s.Json = args.Skip(2).Contains("--json");
                    s.Zorla = args.Skip(2).Contains("--zorla");
                    return args.Length == 2 + (s.Json ? 1 : 0) + (s.Zorla ? 1 : 0) &&
                        Kontroller.GecerliOnarimHedefi(s.Hedef) ? s : null;
                case "--guncelle":
                    s.Kontrol = args.Contains("--kontrol");
                    s.OnSurum = args.Contains("--on-surum");
                    return args.Length == 1 + (s.Kontrol ? 1 : 0) + (s.OnSurum ? 1 : 0) ? s : null;
                case "--kart-dene":
                    return args.Length == 1 || (args.Length == 2 && KartDenemesi.PortAdi(s.Hedef)) ? s : null;
                case "--surum":
                case "--logu-gonder":
                case "--bildir":
                    return args.Length == 1 ? s : null;
                case "--uzak-destek":
                    if (args.Length == 4 && s.Hedef == "ac" && args[2] == "--protokol" &&
                        (args[3] == "auto" || args[3] == "http2"))
                    {
                        s.Protokol = args[3];
                        return s;
                    }
                    return args.Length == 2 && new[] { "ac", "kapat", "durum" }.Contains(s.Hedef) ? s : null;
                default: return null;
            }
        }

        public static int Cikis(Secenekler s, IEnumerable<Durum> durumlar) =>
            s == null ? 2 : durumlar.Any(d => d == Durum.Hata || d == Durum.Uyari) ? 1 : 0;
    }
}
