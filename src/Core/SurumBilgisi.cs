using System;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;

namespace KartOnar
{
    public sealed class SurumBilgisi
    {
        public string Etiket { get; }
        public string Surum { get; }
        public bool OnSurum { get; }
        public Uri ExeUrl { get; }
        public Uri ShaUrl { get; }
        public long? Boyut { get; }

        internal SurumBilgisi(string etiket, bool onSurum, Uri exe, Uri sha, long? boyut)
        {
            Etiket = etiket;
            Surum = etiket.TrimStart('v').Split('+')[0];
            OnSurum = onSurum;
            ExeUrl = exe;
            ShaUrl = sha;
            Boyut = boyut;
        }
    }

    public sealed class GuncellemeKontrolSonucu
    {
        public string MevcutSurum { get; }
        public SurumBilgisi YeniSurum { get; }
        public bool GuncellemeVar => YeniSurum != null;
        public string Notlar { get; }

        internal GuncellemeKontrolSonucu(string mevcut, SurumBilgisi yeni, string notlar = null)
        {
            Notlar = notlar;
            MevcutSurum = mevcut;
            YeniSurum = yeni;
        }
    }

    public static partial class Guncelleme
    {
        private const string Depo = "YusaKarapinar/KartOnar/releases";
        internal const string Api = "https://api.github.com/repos/" + Depo;
        private const string Dosya = "KartOnar.exe";

        private const string IndirmeKoku = "https://github.com/" + Depo + "/download/";

        internal static bool VarlikAdresi(Uri url)
        {
            if (!url.OriginalString.StartsWith(IndirmeKoku, StringComparison.Ordinal)) return false;
            var parcalar = url.OriginalString.Substring(IndirmeKoku.Length).Split('/');
            if (parcalar.Length != 2 || parcalar[1] != Dosya && parcalar[1] != Dosya + ".sha256") return false;
            var etiket = Uri.UnescapeDataString(parcalar[0]);
            Parcalar(etiket);
            return parcalar[0] == etiket || parcalar[0] == Uri.EscapeDataString(etiket);
        }

        internal static bool GuvenilirYonlendirme(Uri kaynak, Uri hedef) =>
            VarlikAdresi(kaynak) && hedef.Scheme == "https" && hedef.IsDefaultPort && hedef.UserInfo == "" &&
            hedef.Host == "release-assets.githubusercontent.com";

        private static string[] Parcalar(string surum)
        {
            const string sayi = @"(0|[1-9][0-9]*)";
            const string ek = @"[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*";
            if (!Regex.IsMatch(surum ?? "", @"\Av?" + sayi + @"\." + sayi + @"\." + sayi +
                "(-" + ek + @")?(\+" + ek + @")?\z"))
                throw new InvalidDataException("Geçersiz sürüm etiketi.");
            var temiz = surum.TrimStart('v').Split('+')[0];
            var tire = temiz.IndexOf('-');
            if (tire >= 0) temiz = temiz.Remove(tire, 1).Insert(tire, ".");
            var parcalar = temiz.Split('.');
            if (parcalar.Skip(3).Any(p => Sayisal(p) && p.Length > 1 && p[0] == '0'))
                throw new InvalidDataException("Geçersiz ön sürüm numarası.");
            return parcalar;
        }

        private static bool Sayisal(string p) => p.All(c => c >= '0' && c <= '9');

        public static int SurumKarsilastir(string a, string b)
        {
            var sol = Parcalar(a);
            var sag = Parcalar(b);
            for (int i = 0; i < Math.Min(sol.Length, sag.Length); i++)
            {
                var x = sol[i];
                var y = sag[i];
                if (x == y) continue;
                if (Sayisal(x) != Sayisal(y)) return Sayisal(x) ? -1 : 1;
                if (Sayisal(x) && x.Length != y.Length) return x.Length.CompareTo(y.Length);
                return string.CompareOrdinal(x, y);
            }
            if (sol.Length == 3 || sag.Length == 3) return sag.Length.CompareTo(sol.Length);
            return sol.Length.CompareTo(sag.Length);
        }

        public static string Sha256Ayristir(string icerik, string beklenenDosyaAdi)
        {
            var eslesme = Regex.Match(icerik.Trim(), @"\A([a-fA-F0-9]{64})(?:[ \t]+\*?" +
                Regex.Escape(beklenenDosyaAdi) + @")?\z");
            if (!eslesme.Success) throw new InvalidDataException("Geçersiz SHA256 dosyası.");
            return eslesme.Groups[1].Value;
        }

        [DataContract]
        private sealed class Yayin
        {
            [DataMember] public string tag_name { get; set; }
            [DataMember] public string body { get; set; }
            [DataMember] public bool draft { get; set; }
            [DataMember] public bool prerelease { get; set; }
            [DataMember] public Varlik[] assets { get; set; }
        }

        [DataContract]
        private sealed class Varlik
        {
            [DataMember] public string name { get; set; }
            [DataMember] public string browser_download_url { get; set; }
            [DataMember] public long? size { get; set; }
        }

        private static T Oku<T>(string json)
        {
            using (var veri = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                return (T)new DataContractJsonSerializer(typeof(T)).ReadObject(veri);
        }

        public static SurumBilgisi ReleaseAyristir(string json, bool onSurumDahil) =>
            Sec(json, onSurumDahil, null);

        private static SurumBilgisi Sec(string json, bool onSurumDahil, string mevcut)
        {
            var yayinlar = YayinlariOku(json, onSurumDahil);
            return Sec(yayinlar, onSurumDahil, onSurumDahil, mevcut);
        }

        private static Yayin[] YayinlariOku(string json, bool liste)
        {
            if (string.IsNullOrWhiteSpace(json)) throw new InvalidDataException("Sürüm yanıtı boş.");
            return (liste ? Oku<Yayin[]>(json) : new[] { Oku<Yayin>(json) }) ??
                throw new InvalidDataException("Sürüm listesi boş.");
        }

        private static SurumBilgisi Sec(Yayin[] yayinlar, bool liste, bool onSurumDahil, string mevcut)
        {
            Yayin secilen = null;
            foreach (var yayin in yayinlar)
            {
                if (yayin == null)
                {
                    if (liste) continue;
                    throw new InvalidDataException("Sürüm bilgisi boş.");
                }
                if (yayin.draft) continue;
                try
                {
                    if ((Parcalar(yayin.tag_name).Length > 3 || yayin.prerelease) && !onSurumDahil) continue;
                }
                catch (InvalidDataException) when (liste) { continue; }
                if (secilen == null || SurumKarsilastir(yayin.tag_name, secilen.tag_name) > 0)
                    secilen = yayin;
            }
            // Eski, özetsiz yayınlar zaten kuruluysa varlık aranmaz.
            if (secilen == null || mevcut != null && SurumKarsilastir(secilen.tag_name, mevcut) <= 0) return null;

            Uri Adres(string ad)
            {
                var varlik = secilen.assets?.SingleOrDefault(v => v?.name == ad);
                var yol = IndirmeKoku + secilen.tag_name + "/" + ad;
                if (varlik?.browser_download_url != yol &&
                    varlik?.browser_download_url != IndirmeKoku + Uri.EscapeDataString(secilen.tag_name) + "/" + ad)
                    throw new InvalidDataException("Eksik veya güvenilmeyen sürüm dosyası: " + ad);
                return new Uri(varlik.browser_download_url);
            }

            return new SurumBilgisi(secilen.tag_name, secilen.prerelease, Adres(Dosya),
                Adres(Dosya + ".sha256"), secilen.assets.Single(v => v?.name == Dosya).size);
        }

        /// <summary>Kurulu sürümden hedefe kadar atlanan her sürümün notları, en yeniden eskiye. Not yoksa null.</summary>
        private static string Notlar(Yayin[] yayinlar, string mevcut, SurumBilgisi hedef)
        {
            var secilen = yayinlar.Where(y =>
            {
                if (y == null || y.draft || y.prerelease && !hedef.OnSurum) return false;
                try { return SurumKarsilastir(y.tag_name, mevcut) > 0 && SurumKarsilastir(y.tag_name, hedef.Surum) <= 0; }
                catch (InvalidDataException) { return false; }
            }).ToList();
            secilen.Sort((a, b) => SurumKarsilastir(b.tag_name, a.tag_name));
            var bolumler = secilen.Select(y => new { y.tag_name, Satirlar = NotSatirlari(y.body) })
                .Where(b => b.Satirlar.Length > 0)
                .Select(b => b.tag_name + Environment.NewLine + string.Join(Environment.NewLine, b.Satirlar)).ToArray();
            return bolumler.Length == 0 ? null : string.Join(Environment.NewLine + Environment.NewLine, bolumler);
        }

        // GitHub'ın ürettiği nottan başlığı, yazarı ve bağlantıları çıkarır; öğrenci yalnız değişikliği görür.
        private static string[] NotSatirlari(string not) => (not ?? "").Split('\r', '\n').Select(s => s.Trim())
            .Where(s => s.Length > 0 && s[0] != '#' && !s.StartsWith("**Full Changelog**", StringComparison.Ordinal) &&
                !Regex.IsMatch(s, @"\A\* @\S+ made their first contribution"))
            .Select(s => Regex.Replace(s, @" by @\S+ in https://\S+\z", ""))
            .Select(s => Regex.Replace(s, @"( ?\(#[0-9]+\))+\z", ""))
            .Select(s => Regex.Replace(s, @"\A[*-] ", "• ")).ToArray();

        public static GuncellemeKontrolSonucu KontrolEt(IGuncellemeOrtami ortam, bool onSurumDahil, CancellationToken iptal)
        {
            var json = ortam.JsonGetir(new Uri(onSurumDahil ? Api : Api + "/latest"), iptal);
            return new GuncellemeKontrolSonucu(ortam.MevcutSurum, Sec(json, onSurumDahil, ortam.MevcutSurum));
        }

        /// <summary>
        /// Kararlı sürümü ve notları tek istekten okur. GitHub'ın saatlik sınırı IP başınadır;
        /// aynı ağdaki sınıfta ikinci istek denetimi engelleyebilir.
        /// </summary>
        public static GuncellemeKontrolSonucu NotluKontrolEt(IGuncellemeOrtami ortam, CancellationToken iptal)
        {
            var yayinlar = YayinlariOku(ortam.JsonGetir(new Uri(Api), iptal), true);
            var yeni = Sec(yayinlar, true, false, ortam.MevcutSurum);
            return new GuncellemeKontrolSonucu(ortam.MevcutSurum, yeni,
                yeni == null ? null : Notlar(yayinlar, ortam.MevcutSurum, yeni));
        }
    }
}
