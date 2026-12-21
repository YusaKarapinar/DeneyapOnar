using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace KartOnar
{
    public interface IKapatilacakSurec : IDisposable
    {
        string Ad { get; }
        int Pid { get; }
        bool Cikti { get; }
        bool PenceresiVar { get; }
        void KapanDe();
        bool Bekle(int milisaniye);
        bool Oldur();
    }

    internal static class SurecKapatma
    {
        private static string Etiket(IKapatilacakSurec s) => $"{s.Ad} (PID {s.Pid})";

        private static string Ozet(IKapatilacakSurec[] grup) =>
            string.Join(", ", grup.GroupBy(s => s.Ad, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.Count() == 1 ? Etiket(g.First()) : $"{g.Key} ({g.Count()} süreç)"));

        public static void Kapat(IKapatilacakSurec[] grup, string neden, Func<string, bool> sor, Action<string> log)
        {
            try
            {
                var acik = grup.Where(s => !s.Cikti).ToArray();
                if (acik.Length == 0) return;
                var ad = Ozet(acik);
                log(neden + " • " + ad);
                if (!sor(neden + "\n" + ad + " kapatılsın mı? Önce çalışmalarınızı kaydedin."))
                    throw new OperationCanceledException();

                var pencereVar = false;
                foreach (var surec in acik)
                {
                    if (surec.Cikti || !surec.PenceresiVar) continue;
                    pencereVar = true;
                    surec.KapanDe();
                }
                if (pencereVar)
                {
                    var saat = Stopwatch.StartNew();
                    foreach (var surec in acik)
                    {
                        if (surec.Cikti) continue;
                        var kalanMs = 10000 - saat.ElapsedMilliseconds;
                        if (kalanMs <= 0 || !surec.Bekle((int)kalanMs)) break;
                    }
                }

                var kalan = acik.Where(s => !s.Cikti).ToArray();
                if (kalan.Length == 0) return;
                if (!sor(Ozet(kalan) + " hâlâ açık. Zorla kapatılırsa kaydedilmemiş veriler kaybolabilir. Zorla kapatılsın mı?"))
                    throw new OperationCanceledException();
                foreach (var surec in kalan)
                {
                    if (surec.Cikti || !surec.Oldur()) continue;
                    if (!surec.Bekle(5000)) throw new IOException(Etiket(surec) + " kapanmadı.");
                    log(Etiket(surec) + " zorla kapatıldı.");
                }
            }
            finally { foreach (var surec in grup) surec.Dispose(); }
        }
    }
}
