(() => {
    const maximum = 1024 * 1024;
    const active = new Map();

    function address(base, path) {
        const root = new URL(base);
        const target = new URL(path, root);
        if (root.origin !== location.origin || root.protocol !== "https:" ||
            !/^\/browser\/api\/[^/]+\/$/.test(root.pathname) || root.search || root.hash ||
            !target.pathname.startsWith(root.pathname + "files") || target.origin !== root.origin)
            throw new Error("Invalid file endpoint.");
        return target;
    }

    async function readBounded(response, limit) {
        const reader = response.body?.getReader();
        if (!reader)
            return new Uint8Array();
        const output = new Uint8Array(limit);
        let length = 0;
        try {
            while (true) {
                const { done, value } = await reader.read();
                if (done)
                    return output.subarray(0, length);
                if (length + value.length > limit) {
                    await reader.cancel();
                    throw new Error("File response exceeds the configured limit.");
                }
                output.set(value, length);
                length += value.length;
            }
        } finally {
            reader.releaseLock();
        }
    }

    async function transfer(id, work) {
        const controller = new AbortController();
        const timer = setTimeout(() => controller.abort(), 20000);
        active.set(id, controller);
        try {
            return await work(controller.signal);
        } finally {
            clearTimeout(timer);
            active.delete(id);
        }
    }

    function request(headers, signal, method = "GET", body) {
        return { method, headers, signal, body, credentials: "same-origin", mode: "same-origin",
            redirect: "error", cache: "no-store" };
    }

    window.catalogFiles = {
        abort(id) { active.get(id)?.abort(); },
        async upload(id, base, session, token, input) {
            const file = input.files?.[0];
            if (!file || file.size < 1 || file.size > maximum || !token)
                return { status: 400 };
            const url = address(base, "files");
            url.searchParams.set("fileName", file.name);
            return transfer(id, async signal => {
                const response = await fetch(url, request({
                    "X-Craft-Browser-Session": session,
                    "X-Craft-Antiforgery": token,
                    "Content-Type": "application/octet-stream"
                }, signal, "POST", file));
                if (!response.ok)
                    return { status: response.status };
                const metadata = JSON.parse(new TextDecoder().decode(await readBounded(response, 16384)));
                return { status: response.status, fileId: metadata.id, fileName: metadata.fileName };
            });
        },
        async download(id, base, session, fileId) {
            const headers = { "X-Craft-Browser-Session": session };
            return transfer(id, async signal => {
                const encoded = encodeURIComponent(fileId);
                const metadataResponse = await fetch(address(base, "files/" + encoded + "/metadata"), request(headers, signal));
                if (!metadataResponse.ok)
                    return { status: metadataResponse.status };
                const metadata = JSON.parse(new TextDecoder().decode(await readBounded(metadataResponse, 16384)));
                if (metadata.sizeInBytes > maximum)
                    return { status: 413 };
                const response = await fetch(address(base, "files/" + encoded), request(headers, signal));
                if (!response.ok)
                    return { status: response.status };
                const bytes = await readBounded(response, maximum);
                const blobUrl = URL.createObjectURL(new Blob([bytes], { type: "application/octet-stream" }));
                const anchor = document.createElement("a");
                anchor.href = blobUrl;
                anchor.download = metadata.fileName;
                document.body.appendChild(anchor);
                anchor.click();
                anchor.remove();
                setTimeout(() => URL.revokeObjectURL(blobUrl), 1000);
                return { status: response.status, fileId: metadata.id, fileName: metadata.fileName };
            });
        }
    };
})();
