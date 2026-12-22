using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace KartOnar
{
    /// <summary>Etiketteki atölye numarası ve bu kurulumun rastgele kimliği. İkisi de bilinmeyebilir.</summary>
    public sealed class AtolyeBilgisi
    {
        public const int EnBuyuk = 999;
        public static readonly AtolyeBilgisi Bos = new AtolyeBilgisi(null, null);

        public int? Numara { get; }
        public string Kimlik { get; }

        public AtolyeBilgisi(int? numara, string kimlik)
        {
            Numara = numara;
            Kimlik = kimlik;
        }

        public string PcMetni => Numara == null ? null : "PC " + Numara.Value.ToString(CultureInfo.InvariantCulture);

        /// <summary>Eğitmen aracı da kimliğin ilk sekiz karakterini gösterir.</summary>
        public string Metin => string.Join(" · ",
            new[] { PcMetni, Kimlik == null ? null : "Kimlik " + Kimlik.Substring(0, 8) }.Where(s => s != null));

        /// <summary>Etikette olabilecek baştaki sıfırları kabul eder.</summary>
        public static int? NumaraCoz(string metin)
        {
            metin = (metin ?? "").Trim();
            if (!Regex.IsMatch(metin, @"\A[0-9]{1,3}\z")) return null;
            int sayi = int.Parse(metin, CultureInfo.InvariantCulture);
            return sayi == 0 ? (int?)null : sayi;
        }

        internal static bool KimlikGecerli(string kimlik) => Regex.IsMatch(kimlik ?? "", @"\A[0-9a-f]{32}\z");
    }

    /// <summary>Korumalı kökteki numara ve kimlik dosyası. Güvenilmeyen veya bozuk içerik yok sayılır.</summary>
    internal sealed class AtolyeDosyasi
    {
        private const string NumaraBasi = "NUMARA ", KimlikBasi = "KIMLIK ";
        private readonly string yol;
        private readonly Action<string> dogrula;

        /// <param name="dogrula">Dosyayı yalnız yöneticilerin yazabildiğini denetler, aksi hâlde hata verir.</param>
        public AtolyeDosyasi(string yol, Action<string> dogrula)
        {
            this.yol = yol;
            this.dogrula = dogrula;
        }

        /// <summary>Hiçbir okuma hatası uygulamayı durdurmaz.</summary>
        public AtolyeBilgisi Oku()
        {
            try { return Coz(); }
            catch (Exception) { return AtolyeBilgisi.Bos; }
        }

        public AtolyeBilgisi KimlikHazirla()
        {
            var bilgi = Coz();
            return bilgi.Kimlik != null ? bilgi : Yaz(bilgi.Numara, null);
        }

        /// <summary>Numara bir kez yazılır; kayıtlı numara değiştirilemez.</summary>
        public AtolyeBilgisi NumaraYaz(int numara)
        {
            if (numara < 1 || numara > AtolyeBilgisi.EnBuyuk) throw new ArgumentOutOfRangeException(nameof(numara));
            var bilgi = Coz();
            if (bilgi.Numara != null)
                throw new InvalidOperationException("Bu bilgisayarın numarası zaten " + bilgi.PcMetni + ".");
            return Yaz(numara, bilgi.Kimlik);
        }

        private bool Guvenilir()
        {
            try { dogrula(yol); return true; }
            catch (UnauthorizedAccessException) { return false; }
            catch (InvalidDataException) { return false; }
        }

        // Geçici G/Ç hatası yukarı iletilir; yoksa yazma işlemi sağlam kaydı boş sanıp ezerdi.
        private AtolyeBilgisi Coz()
        {
            if (!File.Exists(yol) || !Guvenilir() || new FileInfo(yol).Length > 256) return AtolyeBilgisi.Bos;
            int? numara = null;
            string kimlik = null;
            foreach (var satir in File.ReadAllLines(yol))
            {
                if (satir.StartsWith(NumaraBasi, StringComparison.Ordinal))
                    numara = AtolyeBilgisi.NumaraCoz(satir.Substring(NumaraBasi.Length));
                else if (satir.StartsWith(KimlikBasi, StringComparison.Ordinal) &&
                    AtolyeBilgisi.KimlikGecerli(satir.Substring(KimlikBasi.Length)))
                    kimlik = satir.Substring(KimlikBasi.Length);
            }
            return new AtolyeBilgisi(numara, kimlik);
        }

        private AtolyeBilgisi Yaz(int? numara, string kimlik)
        {
            var bilgi = new AtolyeBilgisi(numara, kimlik ?? Guid.NewGuid().ToString("N"));
            var satirlar = new List<string> { KimlikBasi + bilgi.Kimlik };
            if (numara != null) satirlar.Add(NumaraBasi + numara.Value.ToString(CultureInfo.InvariantCulture));
            Yollar.BaglantiEngelle(yol);
            var gecici = yol + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllLines(gecici, satirlar);
                // File.Replace eski dosyanın izinlerini korur; güvenilmeyen dosyada bu istenmez.
                if (File.Exists(yol) && Guvenilir()) File.Replace(gecici, yol, null);
                else
                {
                    File.Delete(yol);
                    File.Move(gecici, yol);
                }
            }
            finally { File.Delete(gecici); }
            return bilgi;
        }
    }

    /// <summary>
    /// Eğitmen aracının bilgisayarı yerel ağda tanıması için sshd'nin sürüm satırına eklenen metin.
    /// Yeni bir dinleyici açılmaz; satır yalnız sshd çalışırken ve 22 numaralı porta erişebilene görünür.
    /// Biçim scripts/baglan.py ile ortaktır.
    /// </summary>
    internal static class AtolyeDuyurusu
    {
        private const string Bas = "KartOnar/1 ", Ayar = "VersionAddendum ";
        // SSH sürüm satırı en çok 255 karakterdir; başında OpenSSH sürümü de bulunur.
        private const int Sinir = 200;

        private static string Kodla(string metin) =>
            Convert.ToBase64String(Encoding.UTF8.GetBytes(metin)).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        public static string Olustur(AtolyeBilgisi atolye, string bilgisayar, string hesap, DateTimeOffset bitis)
        {
            if (atolye?.Kimlik == null || string.IsNullOrEmpty(bilgisayar) || string.IsNullOrEmpty(hesap)) return null;
            var metin = Bas + (atolye.Numara?.ToString(CultureInfo.InvariantCulture) ?? "-") + " " + atolye.Kimlik + " " +
                bitis.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture) + " " +
                Kodla(bilgisayar) + " " + Kodla(hesap.Substring(hesap.LastIndexOf('\\') + 1));
            return metin.Length <= Sinir ? metin : null;
        }

        /// <summary>Eski duyuruyu kaldırır. sshd ilk değeri kullandığı için yenisi başa yazılır.</summary>
        public static string Ekle(string ayar, string duyuru)
        {
            var temiz = Regex.Replace(ayar, @"^[ \t]*" + Ayar + Bas + @"[^\n]*\n", "",
                RegexOptions.Multiline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return duyuru == null ? temiz : Ayar + duyuru + "\r\n" + temiz;
        }
    }
}
