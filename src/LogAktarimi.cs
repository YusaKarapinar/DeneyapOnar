using System;
using System.IO;
using System.Net;

namespace KartOnar
{
    internal sealed class HttpLogAktarici : ILogAktarici
    {
        public string KokAdres { get; }
        public HttpLogAktarici(string url)
        {
            if (!LogGonderimi.Adres(url)) throw new InvalidOperationException("Log gönderimi yapılandırılmamış.");
            KokAdres = url.TrimEnd('/');
        }

        public string Gonder(byte[] json)
        {
            var istek = WebRequest.CreateHttp(KokAdres + "/log");
            istek.Method = "POST";
            istek.AllowAutoRedirect = false;
            istek.Timeout = istek.ReadWriteTimeout = 15000;
            istek.ContentType = "application/json";
            istek.ContentLength = json.Length;
            using (var akim = istek.GetRequestStream()) akim.Write(json, 0, json.Length);
            using (var yanit = (HttpWebResponse)istek.GetResponse())
            using (var oku = new StreamReader(yanit.GetResponseStream()))
            {
                if (yanit.StatusCode != HttpStatusCode.Created) throw new InvalidDataException("Log gönderimi reddedildi.");
                return oku.ReadToEnd();
            }
        }
    }
}
