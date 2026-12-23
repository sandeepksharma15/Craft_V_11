# Craft.Blazor

Optional, render-mode-independent Blazor primitives. No server, EF, authentication,
permission or UI-vendor dependency.

`BrowserHttpMessageHandler` lets a typed `HttpClient`/Craft.HttpServices client
make bounded same-origin HTTPS JSON requests through the active browser, whether
the component runs in an Interactive Server circuit or WebAssembly. Include
`_content/Craft.Blazor/browser-api.js` once before Blazor starts. Construct the
handler after the first interactive render, using a trusted API directory and
server-issued session identifier. The host must validate the
`X-Craft-Browser-Session` header against the actual authenticated cookie ticket
and require native antiforgery (`X-Craft-Antiforgery`) on unsafe methods. Set the
request token from an authenticated API response and clear it on access changes.
The handler does not forward bearer credentials or cookies from a circuit,
redirect requests, retry mutations, or provide streaming/file transport. Both
request and successful response bodies are limited to 16 KiB (compatible with
the default SignalR message size); use a separate appropriate transport for
large payloads. It does not authenticate or authorize.

See the Catalog interactive reference for host configuration and lifetime
management. It is not a deployment or session-revocation policy.
