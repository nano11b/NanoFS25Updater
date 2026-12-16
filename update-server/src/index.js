/**
 * Serves signed NanoFS25Updater release envelopes from Workers KV.
 * Installer binaries stay on GitHub Releases; this Worker only hosts the
 * RSA-PSS signed manifest the desktop client verifies locally.
 */

const CHANNELS = new Set(["stable", "beta"]);

export default {
  async fetch(request, env) {
    const url = new URL(request.url);
    if (request.method !== "GET" && request.method !== "HEAD") {
      return json({ error: "method_not_allowed" }, 405, { Allow: "GET, HEAD" });
    }

    if (url.pathname === "/" || url.pathname === "/health") {
      return json({
        service: "nanofs25-updater-updates",
        product: "NanoFS25Updater",
        channels: [...CHANNELS],
        manifests: {
          stable: "/v1/channels/stable/latest.json",
          beta: "/v1/channels/beta/latest.json",
        },
      });
    }

    const match = url.pathname.match(/^\/v1\/channels\/(stable|beta)\/latest\.json$/);
    if (!match) return json({ error: "not_found" }, 404);

    const channel = match[1];
    const body = await env.RELEASES.get("channel:" + channel);
    if (!body) return json({ error: "channel_empty", channel }, 404);

    const headers = {
      "Cache-Control": "public, max-age=60",
      "Content-Type": "application/json; charset=utf-8",
    };
    if (request.method === "HEAD") return new Response(null, { status: 200, headers });
    return new Response(body, { status: 200, headers });
  },
};

function json(value, status = 200, extra = {}) {
  return new Response(JSON.stringify(value), {
    status,
    headers: {
      "Cache-Control": "no-store",
      "Content-Type": "application/json; charset=utf-8",
      ...extra,
    },
  });
}
