# Static files: browser caching

**Where:** `ApiPipelineExtensions.CreateStaticFileOptions` (`TrivyOperator.Dashboard.Composition/Api/ApiApplicationPipelineExtensions.cs`), used by the static file middleware and by the `index.html` fallback.

## The rule

The backend serves the Angular build from `wwwroot` and sets `Cache-Control` by the kind of file:

| Files | `Cache-Control` | Why |
|---|---|---|
| `index.html` | `no-cache, no-store, must-revalidate` (plus `Pragma: no-cache`, `Expires: 0`) | never stored: a new release must be picked up at once |
| hashed build outputs: `main-*.js`, `polyfills-*.js`, `styles-*.css`, `chunk-*.js`, `media/openng-icons-*` | `public,max-age=2592000,immutable` (30 days, no check) | the name changes when the content does (`name-XXXXXXXX.ext`, 8 upper case letters / digits), so a cached copy is never stale |
| everything else: `assets/*` (icons, favicon.svg, images), `favicon.ico` | `no-cache` | the name stays when the content changes |

A file counts as hashed when its name matches `-[A-Z0-9]{8}\.[a-z0-9]+$` (the names the Angular build gives its outputs).

## How `no-cache` works

`no-cache` does not mean "not cached". The browser keeps the file, but asks the server before each use whether it changed. The static file middleware already sends an `ETag` (a fingerprint of the file) and a `Last-Modified` with each file; the browser sends them back (`If-None-Match` / `If-Modified-Since`), and the server answers `304 Not Modified` with no body while the file is unchanged, or the new file otherwise.

Cost: one small request (a 304) per such file on a full page load, a few dozen at most (the icons). The app is a single-page app, so this happens on load and reload, not on navigation.

## Why it changed

Before, every file except `index.html` got `public,max-age=2592000,immutable`. For the files whose names do not change (the favicon, the icons, the images in `assets/`), a change could take up to 30 days to reach a browser that had them cached, and a reload did not help (`immutable`). Found when the new favicon did not show in prod.

## Overriding it

The headers are set by the app, so an ingress controller (or any reverse proxy in front of it) can override them, e.g. to cache the `assets/` files for a while instead of revalidating them:

- ingress-nginx: a `configuration-snippet` / `server-snippet` with `more_set_headers "Cache-Control: public, max-age=86400";` for a `location` (the snippet annotations must be allowed in the controller);
- Traefik: a `headers` middleware with `customResponseHeaders`.

Only override the files without a hash in their name: caching `index.html` or the unhashed files for long brings back the stale files problem.

## Compression

The Docker build writes compressed copies next to the `.js`, `.css` and `.svg` files (`main-X.js.br`, `main-X.js.gz`; gzip -9, brotli 11: done once at build, so the best levels). The app serves them, no compression at runtime:

- `PrecompressedStaticFilesMiddleware` (`TrivyOperator.Dashboard.Infrastructure.StaticFiles`) runs right before `UseStaticFiles`, GET/HEAD only: when the browser's `Accept-Encoding` allows `br` (else `gzip`) and the copy exists, the request is pointed at it;
- the static file middleware serves the copy with the content type of the original (`PrecompressedContentTypeProvider`), `Content-Encoding: br` / `gzip`, and the caching rule above for the original name (`main-X.js.br` is a hashed file);
- every file that has a copy gets `Vary: Accept-Encoding`, whichever version is sent, so a shared cache keeps them apart;
- each copy is a file of its own, so it has its own `ETag`: a cached br copy and an uncompressed one never mix.

`index.html` is not compressed: it is served only by the fallback (authorization), and it is small. In a local run `wwwroot` has no copies, so the middleware never kicks in.

The file types are listed twice, in the Dockerfile and in the middleware (so the API requests skip the file system check): keep them in step. An ingress that compresses itself (ingress-nginx `use-gzip`, Traefik `compress`) leaves an already encoded response alone.
