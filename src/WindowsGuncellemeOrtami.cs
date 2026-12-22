using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;

namespace KartOnar
{
    internal sealed class WindowsGuncellemeOrtami : IGuncellemeOrtami
    {
        public string MevcutExeYolu => Assembly.GetExecutingAssembly().Location;
        public string MevcutSurum => Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>().InformationalVersion.Split('+')[0];
        public string OnbellekDizini => Path.Combine(KorumaliDizin.Kok, "cache", "guncelle");
        public bool Cevrimdisi => Directory.Exists(Path.Combine(Path.GetDirectoryName(MevcutExeYolu), "payload"));

        public string JsonGetir(Uri url, CancellationToken iptal)
        {
            using (var veri = new MemoryStream())
            {
                Indir(url, veri, null, iptal);
                return Encoding.UTF8.GetString(veri.ToArray());
            }
        }

        public void Indir(Uri url, Stream hedef, Action<long, long?> ilerleme, CancellationToken iptal)
        {
            if (url.OriginalString != Guncelleme.Api && url.OriginalString != Guncelleme.Api + "/latest" &&
                !Guncelleme.VarlikAdresi(url))
                throw new InvalidDataException("Güvenilmeyen güncelleme adresi.");
            Aktar(url, hedef, ilerleme, iptal);
        }

        private void Aktar(Uri url, Stream hedef, Action<long, long?> ilerleme, CancellationToken iptal)
        {
            iptal.ThrowIfCancellationRequested();
            var protokol = ServicePointManager.SecurityProtocol;
            if (protokol != SecurityProtocolType.SystemDefault)
                ServicePointManager.SecurityProtocol = Guncelleme.GuvenliProtokol(protokol);
            var istek = (HttpWebRequest)WebRequest.Create(url);
            istek.UserAgent = "KartOnar/" + MevcutSurum;
            istek.AllowAutoRedirect = false;
            // Sürüm listesi sıkıştırılınca yaklaşık onda birine iner; exe boyutu ilerleme için olduğu gibi kalır.
            if (url.Host == "api.github.com") istek.AutomaticDecompression = DecompressionMethods.GZip;
            istek.Timeout = istek.ReadWriteTimeout = 10000;
            try
            {
                using (iptal.Register(istek.Abort))
                using (var yanit = (HttpWebResponse)istek.GetResponse())
                {
                    if (yanit.StatusCode == HttpStatusCode.Found &&
                        Uri.TryCreate(yanit.Headers["Location"], UriKind.Absolute, out var cdn) &&
                        Guncelleme.GuvenilirYonlendirme(url, cdn))
                    {
                        Aktar(cdn, hedef, ilerleme, iptal);
                        return;
                    }
                    if (yanit.StatusCode != HttpStatusCode.OK)
                        throw new InvalidDataException("Beklenmeyen GitHub yanıtı: " + (int)yanit.StatusCode);
                    using (var kaynak = yanit.GetResponseStream())
                        IndirmeDurumu.Kopyala(kaynak, hedef, yanit.ContentLength, iptal,
                            d => ilerleme?.Invoke(d.Alinan, d.Toplam));
                }
            }
            catch (Exception) when (iptal.IsCancellationRequested) { throw new OperationCanceledException(iptal); }
        }

        public string SurumYokla(string exeYolu) =>
            new Komut().Calistir(new KomutIstegi(KomutAraci.Varsayilan, exeYolu, "--surum")
            { SureSiniri = TimeSpan.FromSeconds(10) }).Cikti.Trim();

        public void YeniSureciBaslat(string exeYolu)
        {
            using (var surec = Process.Start(new ProcessStartInfo(exeYolu) { UseShellExecute = false }))
                if (surec == null) throw new InvalidOperationException("Yeni sürüm başlatılamadı.");
        }
    }
}
