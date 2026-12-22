using System;
using System.Collections.Generic;

namespace KartOnar
{
    // Arka plandaki işin satırlarını sırası gelene kadar tutar. Böylece SSH adımlarının
    // satırları arasına girmez ve günlüğe aynı anda iki iş yazmaz.
    internal sealed class BekletilenGunluk
    {
        private readonly object kilit = new object();
        private readonly Action<string> log;
        private readonly Action<IndirmeDurumu> indirme;
        private List<string> bekleyen = new List<string>();

        public BekletilenGunluk(Action<string> log, Action<IndirmeDurumu> indirme)
        {
            this.log = log;
            this.indirme = indirme;
        }

        public void Yaz(string satir)
        {
            lock (kilit)
                if (bekleyen != null) bekleyen.Add(satir); else log(satir);
        }

        /// <summary>Bekletme sürerken ilerleme gösterilmez; SSH adımının yerini almasın.</summary>
        public void Ilerlet(IndirmeDurumu durum)
        {
            lock (kilit)
                if (bekleyen == null) indirme(durum);
        }

        /// <summary>Biriken satırları yazar. Sonraki satırlar doğrudan geçer.</summary>
        public void Birak()
        {
            lock (kilit)
            {
                bekleyen?.ForEach(log);
                bekleyen = null;
            }
        }
    }
}
