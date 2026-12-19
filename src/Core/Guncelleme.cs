using System;
using System.IO;
using System.Net;
using System.Threading;

namespace DeneyapOnar
{
    public interface IGuncellemeOrtami
    {
        string MevcutExeYolu { get; }
        string MevcutSurum { get; }
        string OnbellekDizini { get; }
        bool Cevrimdisi { get; }
        string JsonGetir(Uri url, CancellationToken iptal);
        void Indir(Uri url, Stream hedef, Action<long, long?> ilerleme, CancellationToken iptal);
        string SurumYokla(string exeYolu);
        void YeniSureciBaslat(string exeYolu);
    }

    public static partial class Guncelleme
    {
        internal static SecurityProtocolType GuvenliProtokol(SecurityProtocolType protokol) =>
            protokol == SecurityProtocolType.SystemDefault ? protokol :
            SecurityProtocolType.Tls12 | (protokol & SecurityProtocolType.Tls13);

        public static string Uygula(IGuncellemeOrtami ortam, SurumBilgisi hedef, bool yenidenBaslat,
            Action<string> log, Action<long, long?> ilerleme, CancellationToken iptal)
        {
            if (SurumKarsilastir(hedef.Surum, ortam.MevcutSurum) <= 0)
                throw new InvalidOperationException("Yalnız daha yeni bir sürüm kurulabilir.");
            var mevcut = ortam.MevcutExeYolu;
            var yeni = mevcut + ".yeni";
            var eski = mevcut + ".old";
            var surumDizini = Path.Combine(ortam.OnbellekDizini, hedef.Surum);
            var dizin = Path.Combine(surumDizini, Guid.NewGuid().ToString("N"));
            var exe = Path.Combine(dizin, Dosya);
            var parca = exe + ".part";
            foreach (var yol in new[] { mevcut, yeni, eski, dizin }) Yollar.BaglantiEngelle(yol);
            if ((File.GetAttributes(mevcut) & FileAttributes.ReadOnly) != 0)
                throw new UnauthorizedAccessException("Uygulama salt okunur.");
            iptal.ThrowIfCancellationRequested();
            var sha = Sha256Ayristir(ortam.JsonGetir(hedef.ShaUrl, iptal), Dosya);
            Directory.CreateDirectory(dizin);
            bool kopyalandi = false;
            try
            {
                using (var dosya = new FileStream(parca, FileMode.CreateNew, FileAccess.Write))
                    ortam.Indir(hedef.ExeUrl, dosya, ilerleme, iptal);
                PaketDeposu.Dogrula(parca, sha);
                File.Move(parca, exe);
                iptal.ThrowIfCancellationRequested();
                log?.Invoke("Yeni sürümün çalışabilirliği sınanıyor.");
                try
                {
                    if (ortam.SurumYokla(exe) != hedef.Surum)
                        throw new InvalidDataException("Bildirilen sürüm beklenen etiketle uyuşmuyor.");
                }
                catch (Exception hata)
                {
                    throw new InvalidOperationException("Yeni sürüm doğrulanamadı. Windows Akıllı Uygulama Denetimi (SAC) " +
                        "engellemiş olabilir. Mevcut sürüm korundu. " + hata.Message, hata);
                }

                Yollar.BaglantiEngelle(yeni);
                File.Delete(yeni);
                File.Copy(exe, yeni, overwrite: true);
                kopyalandi = true;
                PaketDeposu.Dogrula(yeni, sha);
                iptal.ThrowIfCancellationRequested();
                // Bu noktadan sonra iptal alınmaz. Taşıma veya başlatma hatasında geri dön.
                File.Delete(eski);
                File.Move(mevcut, eski);
                try
                {
                    File.Move(yeni, mevcut);
                    kopyalandi = false;
                    if (yenidenBaslat) ortam.YeniSureciBaslat(mevcut);
                }
                catch (Exception hata)
                {
                    GeriAl(mevcut, !kopyalandi, hata, File.Delete);
                    throw;
                }
                return hedef.Surum;
            }
            finally
            {
                if (kopyalandi) Temizle(yeni, log);
                Temizle(parca, log);
                Temizle(exe, log);
                try
                {
                    Directory.Delete(dizin);
                    try { Directory.Delete(surumDizini); }
                    catch (IOException) { } // Başka bir işlem aynı sürümü hazırlıyor olabilir.
                }
                catch (IOException hata) { log?.Invoke(hata.Message); }
                catch (UnauthorizedAccessException hata) { log?.Invoke(hata.Message); }
            }
        }

        internal static void GeriAl(string mevcut, bool yeniTasindi, Exception asilHata, Action<string> sil)
        {
            var eski = mevcut + ".old";
            for (int deneme = 1; ; deneme++)
            {
                try
                {
                    if (yeniTasindi)
                    {
                        sil(mevcut);
                        yeniTasindi = false;
                    }
                    File.Move(eski, mevcut);
                    return;
                }
                catch (Exception hata) when (hata is IOException || hata is UnauthorizedAccessException)
                {
                    if (deneme == 4)
                    {
                        var durum = File.Exists(eski) ? "Yedek korundu" : "Yedek bulunamadı";
                        throw new IOException($"{asilHata.Message} Geri yükleme başarısız. {durum}: {eski}. {hata.Message}", asilHata);
                    }
                    Thread.Sleep(250);
                }
            }
        }

        public static void EskiKopyayiTemizle(string mevcutExeYolu, Action<string> log) =>
            Temizle(mevcutExeYolu + ".old", log, 4);

        private static void Temizle(string yol, Action<string> log, int deneme = 1)
        {
            while (true)
            {
                try
                {
                    Yollar.BaglantiEngelle(yol);
                    File.Delete(yol);
                    return;
                }
                catch (Exception hata) when (hata is IOException || hata is UnauthorizedAccessException || hata is InvalidDataException)
                {
                    if (--deneme == 0) { log?.Invoke(hata.Message); return; }
                    Thread.Sleep(250);
                }
            }
        }
    }
}
