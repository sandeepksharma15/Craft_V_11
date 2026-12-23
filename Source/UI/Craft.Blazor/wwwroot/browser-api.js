(() => {
    const active = new Map();
    const limit = 16 * 1024;

    function trustedUrl(request) {
        const base = new URL(request.baseAddress);
        const target = new URL(request.url);
        if (base.origin !== location.origin || target.origin !== location.origin ||
            base.protocol !== "https:" || !base.pathname.endsWith("/") ||
            !target.pathname.startsWith(base.pathname) || base.search || base.hash ||
            target.hash || base.username || base.password || target.username || target.password)
            throw new Error("Invalid browser API destination.");
        return target;
    }

    async function readBounded(response) {
        if (!response.body)
            return "";
        const reader = response.body.getReader();
        const bytes = new Uint8Array(limit);
        let length = 0;
        try {
            while (true) {
                const { done, value } = await reader.read();
                if (done)
                    return btoa(String.fromCharCode(...bytes.subarray(0, length)));
                if (length + value.length > limit) {
                    await reader.cancel();
                    if (!response.ok)
                        return null;
                    throw new Error("Response size limit exceeded.");
                }
                bytes.set(value, length);
                length += value.length;
            }
        } finally {
            reader.releaseLock();
        }
    }

    window.craftBrowserApi = {
        async send(request) {
            const url = trustedUrl(request);
            const safe = request.method === "GET" || request.method === "HEAD";
            if (!safe && !["POST", "PUT", "PATCH", "DELETE"].includes(request.method))
                throw new Error("Invalid HTTP method.");
            if (!safe && !request.antiforgery)
                throw new Error("Missing antiforgery token.");

            const headers = new Headers({
                "Accept": "application/json",
                "X-Craft-Browser-Session": request.session
            });
            if (!safe)
                headers.set("X-Craft-Antiforgery", request.antiforgery);
            if (request.ifMatch)
                headers.set("If-Match", request.ifMatch);
            if (request.ifNoneMatch)
                headers.set("If-None-Match", request.ifNoneMatch);

            let body;
            if (request.body !== null && request.body !== undefined) {
                if (safe || request.body.length > Math.ceil(limit / 3) * 4)
                    throw new Error("Invalid request body.");
                body = Uint8Array.from(atob(request.body), character => character.charCodeAt(0));
                if (body.length > limit)
                    throw new Error("Request size limit exceeded.");
                headers.set("Content-Type", "application/json");
            }

            const controller = new AbortController();
            const timeout = setTimeout(() => controller.abort(), 20000);
            active.set(request.id, controller);
            try {
                const response = await fetch(url, {
                    method: request.method,
                    credentials: "same-origin",
                    mode: "same-origin",
                    redirect: "error",
                    cache: "no-store",
                    headers,
                    body,
                    signal: controller.signal
                });
                return {
                    status: response.status,
                    contentType: response.headers.get("Content-Type"),
                    eTag: response.headers.get("ETag"),
                    body: await readBounded(response)
                };
            } finally {
                clearTimeout(timeout);
                active.delete(request.id);
            }
        },
        abort(id) {
            active.get(id)?.abort();
        }
    };
})();
