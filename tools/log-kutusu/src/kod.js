const alfabe = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";
export function kodUret() {
  let kod = "";
  while (kod.length < 6) {
    const [b] = crypto.getRandomValues(new Uint8Array(1));
    if (b < 248) kod += alfabe[b % 31];
  }
  return kod;
}

export function gecerli(p) {
  const metin = (x) => typeof x === "string";
  return (
    metin(p?.bilgisayar) &&
    p.bilgisayar.length >= 1 &&
    p.bilgisayar.length <= 64 &&
    metin(p.surum) &&
    p.surum.length >= 1 &&
    p.surum.length <= 32 &&
    metin(p.log) &&
    (p.windows == null || metin(p.windows)) &&
    (p.commit == null || metin(p.commit)) &&
    // Eski sürümler bu dört alanı göndermez.
    (p.otomatik == null || typeof p.otomatik === "boolean") &&
    (p.numara == null ||
      (Number.isInteger(p.numara) && p.numara >= 1 && p.numara <= 999)) &&
    (p.kimlik == null ||
      (metin(p.kimlik) && /^[0-9a-f]{32}$/.test(p.kimlik))) &&
    (p.bitis == null ||
      (Number.isInteger(p.bitis) && p.bitis > 0 && p.bitis < 1e12)) &&
    (!("teshis" in p) ||
      (Array.isArray(p.teshis) &&
        p.teshis.every(
          (s) => metin(s?.ad) && metin(s.durum) && metin(s.mesaj),
        )))
  );
}

export async function yetkili(request, anahtar) {
  if (!anahtar) return false;
  const ozet = (s) =>
    crypto.subtle.digest("SHA-256", new TextEncoder().encode(s));
  return crypto.subtle.timingSafeEqual(
    await ozet(request.headers.get("Authorization") || ""),
    await ozet("Bearer " + anahtar),
  );
}
