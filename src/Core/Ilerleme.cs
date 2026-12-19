using System;
using System.Collections.Generic;

namespace DeneyapOnar
{
    internal sealed class IlerlemeHesabi
    {
        private readonly Queue<(TimeSpan Zaman, long Bayt)> ornekler =
            new Queue<(TimeSpan, long)>();

        internal IlerlemeHesabi() => ornekler.Enqueue((TimeSpan.Zero, 0));

        internal IndirmeDurumu Olc(TimeSpan sure, long alinan, long toplam, bool son = false)
        {
            while (ornekler.Count > 0 && (sure - ornekler.Peek().Zaman).TotalSeconds > 5)
                ornekler.Dequeue();
            ornekler.Enqueue((sure, alinan));
            var ilk = ornekler.Peek();
            var saniye = (sure - ilk.Zaman).TotalSeconds;
            double? hiz = saniye >= 0.1 ? (alinan - ilk.Bayt) / saniye : (double?)null;
            return new IndirmeDurumu(alinan, toplam, sure, son, hiz);
        }

        internal static string GecenMetni(TimeSpan sure) =>
            $"İşlem sürüyor · {(int)sure.TotalMinutes}:{sure.Seconds:00}";
    }

    internal sealed class KonsolEsigi
    {
        private int basamak;
        private TimeSpan son;

        internal bool Yaz(IndirmeDurumu durum)
        {
            if (durum.Gecen < son)
            {
                basamak = 0;
                son = TimeSpan.Zero;
            }
            var yeni = (durum.Yuzde ?? 0) / 10;
            if (!durum.Son && yeni <= basamak && (durum.Gecen - son).TotalSeconds < 5) return false;
            basamak = durum.Son ? 0 : yeni;
            son = durum.Son ? TimeSpan.Zero : durum.Gecen;
            return true;
        }
    }
}
