import { NextResponse, type NextRequest } from "next/server";

// DECISION: Next 16 renamed middleware to proxy (docs 16-proxy.md), so this is src/proxy.ts, not middleware.ts.
// Optimistic check only: the cookie's presence, not its validity. The client handles expiry (D6).
export function proxy(request: NextRequest) {
  const hasRefresh = request.cookies.has("tp_refresh");
  if (request.nextUrl.pathname === "/login") {
    return hasRefresh ? NextResponse.redirect(new URL("/projects", request.url)) : NextResponse.next();
  }
  return hasRefresh ? NextResponse.next() : NextResponse.redirect(new URL("/login", request.url));
}

export const config = {
  // Excludes /api, Next internals, the dev gallery and static files (anything with a dot).
  matcher: ["/((?!api|_next|dev|.*\\..*).*)"],
};
