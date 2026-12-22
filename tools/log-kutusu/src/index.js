import sayfa from "./sayfa.html";
import { kodUret, gecerli, yetkili } from "./kod.js";

const hafta = 604800;
const sinir = 1048576;
// Otomatik günlükler son hakları kullanamaz; destek kodu ve elle paylaşım her zaman yer bulur.
const gunluk = 500, otomatikGunluk = 350;
const ipBasina = 60, otomatikIpBasina = 40;
const hata = (status) => new Response(null, { status });

// Tek nesne, eşzamanlı isteklerde de kod ayırma ve sayaçlar atomik.
export class Kota {
  constructor(ctx) {
    this.storage = ctx.storage;
    this.sql = ctx.storage.sql;
    this.sql.exec(
      "CREATE TABLE IF NOT EXISTS kayit(kod TEXT PRIMARY KEY, zaman INTEGER, ip TEXT)",
    );
  }
  temizle(simdi) {
    const sql = this.sql;
    sql.exec("DELETE FROM kayit WHERE zaman <= ?", simdi - hafta * 1000);
    sql.exec(
      "UPDATE kayit SET ip=NULL WHERE ip IS NOT NULL AND zaman <= ?",
      simdi - 600000,
    );
  }
  async alarm() {
    this.temizle(Date.now());
    const { sonraki } = this.sql
      .exec(
        "SELECT min(zaman + CASE WHEN ip IS NULL THEN 604800000 ELSE 600000 END) AS sonraki FROM kayit",
      )
      .one();
    if (sonraki) await this.storage.setAlarm(sonraki);
  }
  async fetch(request) {
    const { ip, kod, otomatik } = await request.json();
    const simdi = Date.now();
    const sql = this.sql;
    this.temizle(simdi);
    const { gun, adet } = sql
      .exec(
        "SELECT count(*) AS gun, (SELECT count(*) FROM kayit WHERE ip=?) AS adet FROM kayit WHERE zaman>=?",
        ip,
        simdi - (simdi % 86400000),
      )
      .one();
    if (
      gun >= (otomatik ? otomatikGunluk : gunluk) ||
      adet >= (otomatik ? otomatikIpBasina : ipBasina)
    )
      return hata(429);
    const sonuc = sql.exec(
      "INSERT OR IGNORE INTO kayit VALUES(?,?,?)",
      kod,
      simdi,
      ip,
    );
    if (!sonuc.rowsWritten) return hata(409);
    const alarm = await this.storage.getAlarm();
    if (!alarm || alarm > simdi + 600000)
      await this.storage.setAlarm(simdi + 600000);
    return hata(201);
  }
}

const istemciIp = (request) => request.headers.get("CF-Connecting-IP") || "yerel";

// IPv6 istemcisi kendi /64 ağında adres değiştirebilir; ağ tek istemci sayılır.
function agi(ip) {
  if (!ip.includes(":")) return ip;
  const ipv4 = /:ffff:(\d+(?:\.\d+){3})$/i.exec(ip);
  if (ipv4) return ipv4[1];
  const [bas, son] = ip.split("::").map((s) => (s ? s.split(":") : []));
  const sifir = son ? Math.max(0, 8 - bas.length - son.length) : 0;
  return [...bas, ...Array(sifir).fill("0"), ...(son || [])]
    .slice(0, 4)
    .map((grup) => parseInt(grup, 16).toString(16))
    .join(":");
}

async function yukle(request, env, origin) {
  if (+request.headers.get("Content-Length") > sinir) return hata(413);
  if (
    request.headers.get("Content-Type")?.split(";")[0].trim() !==
      "application/json" ||
    !request.body
  )
    return hata(400);
  const ip = istemciIp(request);
  if (!(await env.HIZ.limit({ key: ip })).success) return hata(429);
  const veri = new Uint8Array(sinir);
  let boyut = 0;
  for await (const parca of request.body) {
    if (boyut + parca.length > sinir) return hata(413);
    veri.set(parca, boyut);
    boyut += parca.length;
  }
  let paket, json;
  try {
    json = new TextDecoder("utf-8", { fatal: true }).decode(
      veri.subarray(0, boyut),
    );
    paket = JSON.parse(json);
  } catch {
    return hata(400);
  }
  if (!gecerli(paket)) return hata(400);
  const kota = env.KOTA.get(env.KOTA.idFromName("atolye"));
  for (let i = 0; i < 5; i++) {
    const kod = kodUret();
    if ((await env.LOGS.get("log:" + kod)) !== null) continue;
    const izin = await kota.fetch("https://kota/", {
      method: "POST",
      body: JSON.stringify({ ip, kod, otomatik: paket.otomatik === true }),
    });
    if (izin.status === 409) continue;
    if (izin.status !== 201) return hata(izin.status);
    const { bilgisayar, surum, numara, kimlik, otomatik, teshis = [] } = paket;
    const metadata = {
      kod,
      bilgisayar,
      surum,
      zaman: new Date().toISOString(),
      boyut,
      hataSayisi: teshis.filter((s) => s.durum === "Hata").length,
      ...(numara != null && { numara }),
      ...(kimlik != null && { kimlik }),
      ...(otomatik && { otomatik }),
    };
    await env.LOGS.put("log:" + kod, json, { expirationTtl: hafta, metadata });
    return Response.json(
      {
        kod,
        url: origin + "/log/" + kod,
        silinme: new Date(Date.now() + hafta * 1000).toISOString(),
      },
      { status: 201 },
    );
  }
  return hata(503);
}

async function istek(request, env) {
  const { origin, pathname, searchParams } = new URL(request.url);
  if (request.method === "POST" && pathname === "/log")
    return yukle(request, env, origin);
  if (request.method !== "GET") return hata(405);
  const html = () =>
    new Response(sayfa, {
      headers: { "Content-Type": "text/html; charset=utf-8" },
    });
  if (pathname === "/") return html();
  if (pathname === "/liste") {
    if (!(await yetkili(request, env.EGITMEN_ANAHTARI))) return hata(401);
    const liste = [];
    const tumu = searchParams.has("tumu");
    // Süresi yenilenen destek yeni kayıt göndermez; tam liste tünelin en uzun ömrünü kapsar.
    const sinir = Date.now() - (tumu ? 6 : 2) * 60 * 60 * 1000;
    let cursor;
    do {
      const sayfa = await env.LOGS.list({ prefix: "log:", cursor });
      for (const { metadata } of sayfa.keys) {
        if (metadata.surum === "tunel-kod" && Date.parse(metadata.zaman) < sinir)
          continue;
        liste.push(metadata);
      }
      cursor = sayfa.cursor;
    } while (cursor);
    liste.sort((a, b) => b.zaman.localeCompare(a.zaman));
    if (tumu) return Response.json(liste);
    // Ders sonunda gelen otomatik günlükler destek kodlarını listeden itmesin.
    const son = { true: 0, false: 0 };
    return Response.json(liste.filter((k) => son[!!k.otomatik]++ < 50));
  }
  if (!pathname.startsWith("/log/")) return hata(404);
  let kod;
  try {
    kod = decodeURIComponent(pathname.slice(5))
      .toUpperCase()
      .replace(/[\s-]/g, "");
  } catch {
    return hata(400);
  }
  if (!/^[2-9A-HJ-KM-NP-Z]{6}$/.test(kod)) return hata(400);
  if (
    !(await yetkili(request, env.EGITMEN_ANAHTARI)) &&
    !(await env.HIZ.limit({ key: "oku:" + agi(istemciIp(request)) })).success
  )
    return new Response("Çok fazla istek. Bir dakika sonra yeniden dene.", {
      status: 429,
    });
  const p = await env.LOGS.get("log:" + kod, "json");
  if (!p) return hata(404);
  if (searchParams.get("indir") === "1") {
    const ad = p.bilgisayar.replace(/[^a-zA-Z0-9_-]/g, "_");
    return new Response(p.log, {
      headers: {
        "Content-Type": "text/plain; charset=utf-8",
        "Content-Disposition":
          'attachment; filename="' + ad + "-" + kod + '.log"',
      },
    });
  }
  return searchParams.get("format") === "json" ||
    request.headers.get("Accept")?.includes("application/json")
    ? Response.json(p)
    : html();
}

export default {
  async fetch(request, env) {
    const r = await istek(request, env);
    r.headers.set("Cache-Control", "no-store");
    r.headers.set("X-Robots-Tag", "noindex, nofollow");
    r.headers.set("Referrer-Policy", "no-referrer");
    r.headers.set("X-Content-Type-Options", "nosniff");
    r.headers.set(
      "Content-Security-Policy",
      "default-src 'none'; script-src 'unsafe-inline'; style-src 'unsafe-inline'; connect-src 'self'; frame-ancestors 'none'; base-uri 'none'",
    );
    return r;
  },
};
