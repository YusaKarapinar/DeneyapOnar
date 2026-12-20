using System;
using System.Threading;

namespace KartOnar
{
    internal static class IslemBildirimi
    {
        // Kuyruğa eklenirken etkin olan işlem, bildirim işlendiğinde bitmiş olabilir.
        public static Action Hazirla(Func<CancellationTokenSource> etkin, Action goster)
        {
            var kaynak = etkin();
            return () =>
            {
                var dur = etkin();
                if (dur?.IsCancellationRequested != false) return;
                if (ReferenceEquals(kaynak, dur)) goster();
            };
        }
    }
}
