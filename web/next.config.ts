import type { NextConfig } from "next";

const apiInternalUrl = process.env.API_INTERNAL_URL ?? "http://localhost:8080";

const nextConfig: NextConfig = {
  output: "standalone",
  cacheComponents: true,
  partialPrefetching: true,
  experimental: {
    // Attachments (task 3.4, ADR 0090): the proxy buffers request bodies and cuts them at 10 MiB by default, which is below a
    // 10 MiB file plus multipart framing. 10 MiB + 128 KiB stays above the Api's own request limit (10 MiB + 64 KiB), so the Api
    // always sees the whole body and answers 413 `Tasks.AttachmentTooLarge` itself.
    proxyClientMaxBodySize: 10 * 1024 * 1024 + 128 * 1024,
    // TestAiProvider waits up to 60 s for the provider (O8); the proxy's default 30 s turned slower answers into a plain 500 (WS5 F1).
    // Above the Api's own cap, so the Api always answers first.
    proxyTimeout: 70_000,
  },
  async redirects() {
    return [{ source: "/", destination: "/projects", permanent: false }];
  },
  // Same origin (D5): the browser only talks to the web origin; /api/v1/* is proxied to the Api.
  async rewrites() {
    return [{ source: "/api/:path*", destination: `${apiInternalUrl}/api/:path*` }];
  },
  turbopack: {
    rules: {
      "*.css": {
        loaders: ["@tailwindcss/turbopack"],
        as: "*.css",
      },
    },
  },
};

export default nextConfig;
