using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;

namespace KartOnar
{
    /// <summary>
    /// Eğitmen bilgisayarındaki scripts/dagit.py. Onarım başına bir nesne kullanılır; ağ bir kez aranır.
    /// </summary>
    public sealed class SinifSunucusu
    {
        internal const int Port = 42842;
        internal const string Soru = "KartOnar/1?", Yanit = "KartOnar/1!";
        private const int AramaMs = 2000;
        private const long BoyutSiniri = 1L << 30;
        // Okulun yavaş kablosuz ağı yaklaşık 1 MB/sn verir. Anlık hız bunun dörtte birine, ortalama yarısına inebilir.
        // En büyük paket (706 MB) 1 MB/sn'de yaklaşık 12 dakika sürer, sınırı yaklaşık 23 dakikadır.
        private const long EnAzAnlikHiz = 256 * 1024, EnAzOrtalamaHiz = 512 * 1024;
        private const int BaslangicPayiSn = 30;
        private const int HataSiniri = 2;

        private readonly Func<CancellationToken, IPEndPoint> ara;
        private readonly int durgunlukMs;
        private readonly Func<long, TimeSpan> sureSiniri;
        private IPEndPoint uc;
        private bool arandi;
        private int hataSayisi;

        public SinifSunucusu() : this(iptal => Ara(new IPEndPoint(IPAddress.Broadcast, Port), GecerliYanit, iptal)) { }

        internal SinifSunucusu(Func<CancellationToken, IPEndPoint> ara, int durgunlukMs = 20000,
            Func<long, TimeSpan> sureSiniri = null)
        {
            this.sureSiniri = sureSiniri ?? SureSiniri;
            this.ara = ara;
            this.durgunlukMs = durgunlukMs;
        }

        internal static TimeSpan SureSiniri(long bayt) => TimeSpan.FromSeconds(BaslangicPayiSn + (double)bayt / EnAzOrtalamaHiz);

        /// <summary>Arama yapıldıysa Var beklemeden yanıt verir.</summary>
        internal bool Arandi => arandi;

        internal bool Var(CancellationToken iptal)
        {
            if (!arandi)
            {
                uc = ara(iptal);
                arandi = true;
            }
            // Art arda bozulan sunucu her dosyada yeniden zaman kaybettirmesin.
            return uc != null && hataSayisi < HataSiniri;
        }

        internal static bool GecerliYanit(IPEndPoint uc, byte[] veri)
        {
            var ip = uc.Address.GetAddressBytes();
            return uc.Port == Port && ip.Length == 4 && Encoding.ASCII.GetString(veri) == Yanit &&
                (ip[0] == 10 || (ip[0] == 172 && ip[1] >= 16 && ip[1] <= 31) || (ip[0] == 192 && ip[1] == 168));
        }

        internal static IPEndPoint Ara(IPEndPoint hedef, Func<IPEndPoint, byte[], bool> gecerli, CancellationToken iptal)
        {
            try
            {
                using (var udp = new UdpClient(AddressFamily.InterNetwork))
                {
                    udp.EnableBroadcast = true;
                    var soru = Encoding.ASCII.GetBytes(Soru);
                    udp.Send(soru, soru.Length, hedef);
                    var saat = Stopwatch.StartNew();
                    while (saat.ElapsedMilliseconds < AramaMs)
                    {
                        iptal.ThrowIfCancellationRequested();
                        if (!udp.Client.Poll(100000, SelectMode.SelectRead)) continue;
                        var gelen = new IPEndPoint(IPAddress.Any, 0);
                        byte[] veri;
                        try { veri = udp.Receive(ref gelen); }
                        catch (SocketException hata) when (hata.SocketErrorCode == SocketError.ConnectionReset) { continue; }
                        if (gecerli(gelen, veri)) return gelen;
                    }
                }
            }
            catch (SocketException) { /* Ağ yoksa sunucu da yoktur. */ }
            return null;
        }

        /// <summary>Dosyayı indirip SHA256 ile doğrular. Başarısızlıkta istisna atar, yarım dosyayı çağıran siler.</summary>
        internal void Al(string sha, string hedef, long? boyut, CancellationToken iptal, Action<IndirmeDurumu> bildir)
        {
            try
            {
                using (var dosya = new FileStream(hedef, FileMode.CreateNew, FileAccess.Write))
                    Indir(sha, dosya, boyut, iptal, bildir);
                try { PaketDeposu.Dogrula(hedef, sha); }
                catch (InvalidDataException) { throw new InvalidDataException("SHA256 uyuşmuyor."); }
                hataSayisi = 0;
            }
            catch (Exception) when (iptal.IsCancellationRequested) { throw new OperationCanceledException(iptal); }
            catch (WebException hata) when ((hata.Response as HttpWebResponse)?.StatusCode == HttpStatusCode.NotFound)
            {
                hata.Response.Dispose();
                throw new FileNotFoundException("Dosya sunucuda hazır değil.");
            }
            catch (TimeoutException)
            {
                // Yavaş sunucu her dosyada aynı süreyi yeniden kaybettirir.
                hataSayisi = HataSiniri;
                throw;
            }
            catch (Exception)
            {
                hataSayisi++;
                throw;
            }
        }

        private void Indir(string sha, Stream hedef, long? boyut, CancellationToken iptal, Action<IndirmeDurumu> bildir)
        {
#pragma warning disable SYSLIB0014 // Uygulama net48 hedefler; uyarı yalnız test derlemesinde çıkar.
            var istek = WebRequest.CreateHttp("http://" + uc + "/sha/" + sha.ToLowerInvariant());
#pragma warning restore SYSLIB0014
            istek.Proxy = null;
            istek.AllowAutoRedirect = false;
            istek.KeepAlive = false;
            // Süreyi aşağıdaki kesici yönetir; bunlar yalnız yedektir.
            istek.Timeout = durgunlukMs * 2;
            istek.ReadWriteTimeout = durgunlukMs * 2;
            var enAzBayt = EnAzAnlikHiz * durgunlukMs / 1000;
            var saat = Stopwatch.StartNew();
            HttpWebResponse yanit = null;
            using (var kesici = CancellationTokenSource.CreateLinkedTokenSource(iptal))
            // Bekleyen okuma her çatıda çözülsün diye istekle birlikte yanıt da kapatılır.
            using (kesici.Token.Register(() => { istek.Abort(); yanit?.Dispose(); }))
                try
                {
                    kesici.CancelAfter(durgunlukMs);
                    yanit = (HttpWebResponse)istek.GetResponse();
                    kesici.Token.ThrowIfCancellationRequested();
                    var toplam = yanit.ContentLength;
                    if (yanit.StatusCode != HttpStatusCode.OK || toplam <= 0 || toplam > (boyut ?? BoyutSiniri))
                        throw new InvalidDataException("Yanıt veya dosya boyutu geçersiz.");
                    long onceki = 0;
                    var sinir = sureSiniri(toplam);
                    // Her pencerede yeterli veri gelmeli ve aktarım toplam sınırı aşmamalı; hangisi önce dolarsa keser.
                    void PencereAc()
                    {
                        var kalan = Math.Min((sinir - saat.Elapsed).TotalMilliseconds, durgunlukMs);
                        kesici.CancelAfter((int)Math.Max(kalan, 0));
                    }
                    PencereAc();
                    using (var kaynak = yanit.GetResponseStream())
                        IndirmeDurumu.Kopyala(kaynak, hedef, toplam, iptal, bildir, (alinan, son) =>
                        {
                            if (alinan > toplam || (son && alinan != toplam)) throw new EndOfStreamException("Aktarım yarıda kaldı.");
                            if (alinan < toplam && alinan - onceki < enAzBayt) return;
                            onceki = alinan;
                            PencereAc();
                        });
                }
                catch (Exception) when (kesici.IsCancellationRequested && !iptal.IsCancellationRequested)
                {
                    throw new TimeoutException("Aktarım durdu veya çok yavaş.");
                }
                finally
                {
                    // Dispose kalan gövdeyi okumaya çalışmasın.
                    istek.Abort();
                    yanit?.Dispose();
                }
        }
    }
}
