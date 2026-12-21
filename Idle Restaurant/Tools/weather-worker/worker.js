// Chibi Burger Cafe's weather (2026-11-27): the game asks for the weather of a big city near the player (picked from
// the browser's time zone, never the player's own position) and this asks MET Norway's free Locationforecast on its
// behalf - their terms want an identifying User-Agent, which a browser cannot send, and caching of at least 3 hours
// outside the Nordics (we keep it 3 h everywhere). Data: MET Norway, CC BY 4.0. Deploy: npx wrangler deploy.
const UA = "chibi-burger-cafe/1.0 https://beyzosh.com";
const CACHE_SECONDS = 3 * 3600;

// The only places asked for: the cities in the game's own table (CafeWeather.Cities), so whoever calls this, MET sees
// at most one request per city every 3 hours. Regenerate when that table changes.
const CITIES = new Set(["-1.29,36.82", "-12.05,-77.04", "-23.55,-46.63", "-26.20,28.05", "-27.47,153.03", "-31.95,115.86", "-33.45,-70.67", "-33.87,151.21", "-34.60,-58.38", "-34.93,138.60", "-36.85,174.76", "-37.81,144.96", "-6.21,106.85", "1.35,103.82", "10.48,-66.90", "10.82,106.63", "13.76,100.50", "14.60,120.98", "19.08,72.88", "19.43,-99.13", "21.31,-157.86", "22.32,114.17", "23.81,90.41", "24.71,46.68", "24.86,67.01", "25.03,121.57", "25.20,55.27", "3.14,101.69", "30.04,31.24", "31.23,121.47", "31.77,35.21", "31.95,35.93", "33.45,-112.07", "33.57,-7.59", "33.89,35.50", "34.05,-118.24", "35.68,139.69", "35.69,51.39", "36.75,3.06", "36.81,10.18", "37.57,126.98", "37.98,23.73", "38.72,-9.14", "39.74,-104.99", "4.71,-74.07", "40.41,49.87", "40.42,-3.70", "40.71,-74.01", "41.01,28.98", "41.30,69.24", "41.72,44.79", "41.88,-87.63", "41.90,12.50", "42.70,23.32", "43.24,76.89", "43.65,-79.38", "44.43,26.10", "44.65,-63.57", "44.79,20.45", "47.38,8.54", "47.50,19.04", "48.21,16.37", "48.86,2.35", "49.28,-123.12", "50.08,14.44", "50.45,30.52", "50.85,4.35", "51.51,-0.13", "52.23,21.01", "52.37,4.90", "52.52,13.40", "53.35,-6.26", "53.90,27.56", "55.68,12.57", "55.76,37.62", "59.33,18.07", "59.91,10.75", "6.52,3.38", "60.17,24.94", "61.22,-149.90"]);

// Pages allowed to ask from a browser: beyzosh.com and CrazyGames (any of its domains), and local tests.
const ORIGIN_OK = /^https:\/\/([a-z0-9-]+\.)*(beyzosh\.com|crazygames\.(com|[a-z]{2}|com\.[a-z]{2}|co\.[a-z]{2}))$|^http:\/\/(localhost|127\.0\.0\.1)(:\d+)?$/;

export default {
  async fetch(request, env, ctx) {
    const origin = request.headers.get("Origin");
    if (origin && !ORIGIN_OK.test(origin)) return new Response("forbidden", { status: 403 });
    const cors = { "Access-Control-Allow-Origin": origin || "*", "Access-Control-Allow-Methods": "GET", "Vary": "Origin" };
    if (request.method === "OPTIONS") return new Response(null, { headers: cors });
    const url = new URL(request.url);
    const lat = Number(url.searchParams.get("lat")), lon = Number(url.searchParams.get("lon"));
    if (!Number.isFinite(lat) || !Number.isFinite(lon) || Math.abs(lat) > 90 || Math.abs(lon) > 180)
      return new Response('{"error":"lat/lon"}', { status: 400, headers: { ...cors, "Content-Type": "application/json" } });
    // City level only, one cache entry per city: two decimals at most (MET asks for no more than four).
    const la = lat.toFixed(2), lo = lon.toFixed(2);
    if (!CITIES.has(`${la},${lo}`))
      return new Response('{"error":"city"}', { status: 404, headers: { ...cors, "Content-Type": "application/json" } });
    const key = new Request(`https://chibi-weather.cache/${la}/${lo}`);
    const cache = caches.default;
    let hit = null;
    try { hit = await cache.match(key); } catch (e) { /* a cache hiccup only costs a fresh fetch */ }
    if (hit) return new Response(hit.body, { headers: { ...cors, "Content-Type": "application/json", "X-Cache": "hit" } });

    const met = await fetch(`https://api.met.no/weatherapi/locationforecast/2.0/compact?lat=${la}&lon=${lo}`,
                            { headers: { "User-Agent": UA } });
    if (!met.ok) return new Response(`{"error":"met ${met.status}"}`, { status: 502, headers: { ...cors, "Content-Type": "application/json" } });
    const data = await met.json();
    const now = data?.properties?.timeseries?.[0]?.data;
    const out = JSON.stringify({
      symbol: now?.next_1_hours?.summary?.symbol_code ?? now?.next_6_hours?.summary?.symbol_code ?? "",
      wind: now?.instant?.details?.wind_speed ?? 0,
      temp: now?.instant?.details?.air_temperature ?? null,
    });
    const body = new Response(out, { headers: { "Content-Type": "application/json", "Cache-Control": `public, max-age=${CACHE_SECONDS}` } });
    ctx.waitUntil(cache.put(key, body.clone()).catch(() => {}));
    return new Response(out, { headers: { ...cors, "Content-Type": "application/json", "X-Cache": "miss" } });
  },
};
