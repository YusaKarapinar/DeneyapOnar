import { Miniflare, convertV4MiniflareOptions } from "miniflare";
import { readFileSync } from "node:fs";
import { afterAll, expect, it } from "vitest";
import { kodUret } from "../src/kod.js";

// C#, PowerShell ve Python testleri de aynı örnekleri okur.
const ornekler = JSON.parse(
  readFileSync(
    new URL("../../../tests/Sozlesme/log-paketi.json", import.meta.url),
    "utf8",
  ),
);

const mf = new Miniflare(
  convertV4MiniflareOptions({
    workers: [
      {
        name: "log",
        compatibilityDate: "2026-06-01",
        modules: [
          { type: "ESModule", path: "src/index.js" },
          { type: "ESModule", path: "src/kod.js" },
          { type: "Text", path: "src/sayfa.html" },
        ],
        kvNamespaces: ["LOGS"],
        bindings: { EGITMEN_ANAHTARI: "test" },
        durableObjects: { KOTA: { className: "Kota", useSQLite: true } },
        ratelimits: {
          HIZ: { namespace_id: "1026", simple: { limit: 60, period: 60 } },
        },
      },
    ],
  }),
);
afterAll(() => mf.dispose());
const get = (path, headers) =>
  mf.dispatchFetch("https://ornek.test" + path, { headers });
const paket = {
  bilgisayar: "PC",
  surum: "1",
  log: "<script>alert(1)</script>",
};
const post = (body, headers = {}) =>
  mf.dispatchFetch("https://ornek.test/log", {
    method: "POST",
    headers: { "Content-Type": "application/json", ...headers },
    body,
  });
it("kod, ham log, HTML ve liste", async () => {
  const r = await post(JSON.stringify(paket));
  expect(r.status).toBe(201);
  const { kod, url } = await r.json();
  expect(kod).toMatch(/^[2-9A-HJ-KM-NP-Z]{6}$/);
  expect(url).toBe("https://ornek.test/log/" + kod);
  const path = "/log/" + kod.toLowerCase().replace(/^.../, "$&-");
  expect(await (await get(path + "?format=json")).json()).toEqual(paket);
  const html = await get(path);
  expect(html.headers.get("X-Robots-Tag")).toContain("noindex");
  expect(await html.text()).not.toContain(paket.log);
  const indir = await get(path + "?indir=1");
  expect(indir.headers.get("Content-Disposition")).toContain(
    "PC-" + kod + ".log",
  );
  expect(await indir.text()).toBe(paket.log);
  const liste = await get("/liste", { Authorization: "Bearer test" });
  expect(await liste.json()).toEqual([
    expect.objectContaining({ kod, bilgisayar: "PC", hataSayisi: 0 }),
  ]);
});
it.each(["", "Bearer yanlis"])(
  "sorgu anahtarına izin vermez %s",
  async (Authorization) => {
    expect((await get("/liste?anahtar=test", { Authorization })).status).toBe(
      401,
    );
  },
);
it.each(["{", "null", '{"log":0}', JSON.stringify({ ...paket, teshis: [{}] })])(
  "şema %s",
  async (body) => {
    expect((await post(body)).status).toBe(400);
  },
);
it("isteğe bağlı alanlar null olabilir", async () => {
  const yanit = await post(
    JSON.stringify({ ...paket, commit: null, windows: null }),
  );
  expect(yanit.status).toBe(201);
});
it("numara ve kimlik listede ve kayıtta görünür", async () => {
  const kimlik = "0123456789abcdef".repeat(2);
  const kayit = { ...paket, numara: 12, kimlik, bitis: 1798000000 };
  const { kod } = await (await post(JSON.stringify(kayit))).json();
  expect(await (await get("/log/" + kod + "?format=json")).json()).toEqual(
    kayit,
  );
  const eski = await (await post(JSON.stringify(paket))).json();
  const yanit = await get("/liste", { Authorization: "Bearer test" });
  const liste = await yanit.json();
  expect(liste.find((k) => k.kod === kod)).toMatchObject({
    numara: 12,
    kimlik,
  });
  expect(liste.find((k) => k.kod === eski.kod)).not.toHaveProperty("numara");
  const bos = { ...paket, numara: null, kimlik: null, bitis: null };
  expect((await post(JSON.stringify(bos))).status).toBe(201);
});
it.each([
  { numara: 0 },
  { numara: 1000 },
  { numara: "12" },
  { numara: 1.5 },
  { kimlik: "x" },
  { kimlik: 1 },
  { bitis: 0 },
  { bitis: 1e12 },
  { bitis: "1798000000" },
  { otomatik: "true" },
])("geçersiz atölye alanı %j", async (alan) => {
  expect((await post(JSON.stringify({ ...paket, ...alan }))).status).toBe(400);
});
it.each(ornekler.paketler)("ortak örnek: $ad", async ({ kutu, paket }) => {
  const ip = { "CF-Connecting-IP": "192.0.2.60" };
  const r = await post(JSON.stringify(paket), ip);
  expect(r.status).toBe(kutu ? 201 : 400);
  if (!kutu) return;
  const { kod } = await r.json();
  const kayit = await get("/log/" + kod + "?format=json", ip);
  expect(await kayit.json()).toEqual(paket);
});
it("ortak destek kodları", async () => {
  const { gecerli, gecersiz, yalnizKutuDuzeltir } = ornekler.kodlar;
  const oku = async (kod) =>
    (
      await get("/log/" + encodeURIComponent(kod), {
        "CF-Connecting-IP": "192.0.2.61",
      })
    ).status;
  // Biçimi geçerli ama kaydı olmayan kod 404 alır.
  for (const kod of [...gecerli, ...yalnizKutuDuzeltir])
    expect(await oku(kod), kod).toBe(404);
  for (const kod of gecersiz) expect(await oku(kod), kod).toBe(400);
  // Üretilen kodlar geçerli örneklerdeki harf kümesinin tamamını kullanır.
  const uretilen = Array.from({ length: 1000 }, kodUret).join("");
  expect([...new Set(uretilen)].sort()).toEqual(
    [...new Set(gecerli.join(""))].sort(),
  );
});
it("boyut", async () =>
  expect((await post("x".repeat(1048577))).status).toBe(413));
it("kod doğrulaması", async () => {
  expect((await get("/log/000000")).status).toBe(400);
  expect((await get("/log/k7m-2qx")).status).toBe(404);
});
it("çakışma, IP ve günlük tavan", async () => {
  const ns = await mf.getDurableObjectNamespace("KOTA");
  const kota = ns.get(ns.idFromName("test"));
  const ayir = async (i) =>
    (
      await kota.fetch("https://kota/", {
        method: "POST",
        body: JSON.stringify({
          kod: String(i),
          ip: String(Math.floor(i / 61)),
        }),
      })
    ).status;
  expect(await ayir(0)).toBe(201);
  expect(await ayir(0)).toBe(409);
  for (let i = 1; i < 509; i++)
    expect(await ayir(i)).toBe(i % 61 === 60 || i === 508 ? 429 : 201);
}, 30000);
it("otomatik günlük destek koduna yer bırakır", async () => {
  const ns = await mf.getDurableObjectNamespace("KOTA");
  const ayir = async (nesne, kod, ip, otomatik) =>
    (
      await ns.get(ns.idFromName(nesne)).fetch("https://kota/", {
        method: "POST",
        body: JSON.stringify({ kod: String(kod), ip, otomatik }),
      })
    ).status;
  for (let i = 0; i < 40; i++)
    expect(await ayir("ip", i, "sinif", true)).toBe(201);
  expect(await ayir("ip", 40, "sinif", true)).toBe(429);
  for (let i = 40; i < 60; i++)
    expect(await ayir("ip", i, "sinif", false)).toBe(201);
  expect(await ayir("ip", 60, "sinif", false)).toBe(429);
  for (let i = 0; i < 350; i++)
    expect(await ayir("gun", i, "a" + (i % 10), true)).toBe(201);
  expect(await ayir("gun", 350, "b", true)).toBe(429);
  expect(await ayir("gun", 350, "b", false)).toBe(201);
}, 30000);
it("liste destek kodlarını otomatik günlüklerden ayrı tutar", async () => {
  const kv = await mf.getKVNamespace("LOGS");
  const ekle = (kod, surum, dakika, ek) =>
    kv.put("log:" + kod, "{}", {
      metadata: {
        kod,
        surum,
        zaman: new Date(Date.now() + dakika * 60000).toISOString(),
        ...ek,
      },
    });
  await ekle("DESTEK", "tunel-kod", 1);
  for (let i = 0; i < 60; i++) await ekle("OTO" + i, "1", 2, { otomatik: true });
  const yetki = { Authorization: "Bearer test" };
  const { kod } = await (
    await post(JSON.stringify({ ...paket, otomatik: true }), {
      "CF-Connecting-IP": "192.0.2.41",
    })
  ).json();
  const liste = await (await get("/liste", yetki)).json();
  expect(liste.filter((k) => k.otomatik)).toHaveLength(50);
  expect(liste.map((k) => k.kod)).toContain("DESTEK");
  const tumu = await (await get("/liste?tumu=1", yetki)).json();
  expect(tumu.find((k) => k.kod === kod).otomatik).toBe(true);
  for (let i = 0; i < 60; i++) await kv.delete("log:OTO" + i);
  await kv.delete("log:DESTEK");
}, 30000);
it("otomatik kayıt kota türünü paketten alır", async () => {
  const ip = { "CF-Connecting-IP": "192.0.2.40" };
  const kayit = JSON.stringify({ ...paket, otomatik: true });
  for (let i = 0; i < 40; i++) expect((await post(kayit, ip)).status).toBe(201);
  expect((await post(kayit, ip)).status).toBe(429);
  expect((await post(JSON.stringify(paket), ip)).status).toBe(201);
}, 30000);
it("liste iki, tam liste altı saatten eski tünel kodlarını gizler", async () => {
  const kv = await mf.getKVNamespace("LOGS");
  for (const [kod, surum, dakika] of [
    ["ESKI", "tunel-kod", 361],
    ["YENILENMIS", "tunel-kod", 121],
    ["YENI", "tunel-kod", 119],
    ["LOG", "1", 121],
  ]) {
    const zaman = new Date(Date.now() - dakika * 60000).toISOString();
    await kv.put("log:" + kod, "{}", { metadata: { kod, surum, zaman } });
  }
  for (const yol of ["/liste", "/liste?tumu"]) {
    const yanit = await get(yol, { Authorization: "Bearer test" });
    const kodlar = (await yanit.json()).map((k) => k.kod);
    expect(kodlar).not.toContain("ESKI");
    expect(kodlar).toEqual(expect.arrayContaining(["YENI", "LOG"]));
    expect(kodlar.includes("YENILENMIS")).toBe(yol === "/liste?tumu");
  }
});
it("okuma sınırı IP'ye özeldir ve yüklemeyi etkilemez", async () => {
  const ip = { "CF-Connecting-IP": "192.0.2.1" };
  const yanlis = { ...ip, Authorization: "Bearer yanlis" };
  const dogru = { ...ip, Authorization: "Bearer test" };
  const { kod } = await (await post(JSON.stringify(paket), ip)).json();
  const yol = "/log/" + kod + "?indir=1";
  for (let i = 0; i < 61; i++)
    expect((await get(yol, dogru)).status).toBe(200);
  expect((await get(yol, yanlis)).status).toBe(200);
  const yok = kod === "AAAAAA" ? "/log/BBBBBB" : "/log/AAAAAA";
  for (let i = 0; i < 59; i++)
    expect((await get(yok, ip)).status).toBe(404);
  expect((await get(yol, ip)).status).toBe(429);
  expect((await get(yol, yanlis)).status).toBe(429);
  expect((await get(yok, ip)).status).toBe(429);
  expect((await get(yol, dogru)).status).toBe(200);
  expect((await get(yol, { "CF-Connecting-IP": "192.0.2.2" })).status).toBe(200);
  expect((await post(JSON.stringify(paket), ip)).status).toBe(201);
}, 30000);
it.each([
  ["2001:db8:1:2::1", "2001:DB8:1:2:a:b:c:d", "2001:db8:1:3::1"],
  ["2001:0:0:1::1", "2001::1:a:b:c:d", "2001::2:a:b:c:d"],
  ["::ffff:192.0.2.9", "192.0.2.9", "::ffff:198.51.100.2"],
])("okuma sınırı ağa göre sayar %s", async (ilk, ayni, baska) => {
  const oku = (ip, yol = "/log/AAAAAA", ek = {}) =>
    get(yol, { "CF-Connecting-IP": ip, ...ek });
  for (let i = 0; i < 60; i++) expect((await oku(ilk)).status).toBe(404);
  expect((await oku(ayni)).status).toBe(429);
  expect((await oku(ayni, "/log/aaa-aaa?format=json")).status).toBe(429);
  expect(
    (await oku(ayni, "/log/AAAAAA", { Accept: "application/json" })).status,
  ).toBe(429);
  expect((await oku(baska)).status).toBe(404);
}, 30000);
