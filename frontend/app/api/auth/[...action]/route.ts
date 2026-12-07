import { NextResponse } from "next/server";

const API_BASE = (process.env.API_BASE_URL ?? process.env.NEXT_PUBLIC_API_BASE_URL ?? "http://localhost:5000").replace(/\/$/, "");
const REFRESH_COOKIE = "mediassist.refresh";
const COOKIE_MAX_AGE = 60 * 60 * 24 * 30;

type BackendTokens = { accessToken: string; refreshToken: string; accessTokenExpiresAt: string };
type RouteContext = { params: Promise<{ action: string[] }> };

function responseError(status: number, message: string, code = "authentication_error") {
  return NextResponse.json({ error: { code, message } }, { status });
}
function refreshCookie(value: string, maxAge = COOKIE_MAX_AGE) {
  const secure = process.env.NODE_ENV === "production" ? "; Secure" : "";
  return `${REFRESH_COOKIE}=${encodeURIComponent(value)}; Max-Age=${maxAge}; Path=/api/auth; HttpOnly; SameSite=Lax${secure}`;
}
function readRefreshCookie(request: Request) {
  const cookies = request.headers.get("cookie")?.split(";") ?? [];
  const item = cookies.find(cookie => cookie.trim().startsWith(`${REFRESH_COOKIE}=`));
  if (!item) return null;
  try { return decodeURIComponent(item.trim().slice(REFRESH_COOKIE.length + 1)); } catch { return null; }
}
async function parseResponse(response: Response) {
  try { return await response.json() as Record<string, unknown>; }
  catch { return { error: { code: "authentication_error", message: "The authentication service returned an invalid response." } }; }
}
async function forward(path: string, options: RequestInit) {
  try { return await fetch(`${API_BASE}/api/v1/auth/${path}`, { ...options, cache: "no-store" }); }
  catch { return null; }
}

export async function POST(request: Request, context: RouteContext) {
  const { action = [] } = await context.params;
  if (action.length !== 1 || !["register", "login", "refresh", "logout"].includes(action[0])) {
    return responseError(404, "Authentication endpoint was not found.", "not_found");
  }
  const endpoint = action[0];
  const refreshToken = readRefreshCookie(request);
  let body: Record<string, unknown> = {};
  if (endpoint === "register" || endpoint === "login") {
    try { body = await request.json() as Record<string, unknown>; }
    catch { return responseError(400, "A valid JSON request is required.", "validation_error"); }
  }
  if (endpoint === "refresh" && !refreshToken) return responseError(401, "Your session has ended. Please sign in again.", "unauthorized");
  if (endpoint === "logout" && !refreshToken) return new NextResponse(null, { status: 204, headers: { "Set-Cookie": refreshCookie("", 0) } });

  const optionsFor = (token: string, refreshValue = refreshToken) => ({
    method: "POST",
    headers: { "Content-Type": "application/json", ...(token ? { Authorization: token } : {}) },
    body: JSON.stringify({ refreshToken: refreshValue }),
    signal: request.signal,
  });
  const credentialsOptions = {
    method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(body), signal: request.signal,
  };

  if (endpoint === "register" || endpoint === "login") {
    const result = await forward(endpoint, credentialsOptions);
    if (!result) return responseError(503, "Unable to reach the authentication service. Try again.", "service_unavailable");
    const payload = await parseResponse(result);
    if (!result.ok) return NextResponse.json(payload, { status: result.status });
    const tokens = payload as unknown as BackendTokens;
    if (!tokens.accessToken || !tokens.refreshToken) return responseError(502, "The authentication service returned incomplete credentials.");
    const response = NextResponse.json({ accessToken: tokens.accessToken, accessTokenExpiresAt: tokens.accessTokenExpiresAt }, { status: result.status });
    response.headers.append("Set-Cookie", refreshCookie(tokens.refreshToken));
    return response;
  }

  if (endpoint === "refresh") {
    const result = await forward("refresh", optionsFor(""));
    if (!result) return responseError(503, "Unable to reach the authentication service. Try again.", "service_unavailable");
    const payload = await parseResponse(result);
    if (!result.ok) {
      const response = NextResponse.json(payload, { status: result.status });
      response.headers.append("Set-Cookie", refreshCookie("", 0));
      return response;
    }
    const tokens = payload as unknown as BackendTokens;
    const response = NextResponse.json({ accessToken: tokens.accessToken, accessTokenExpiresAt: tokens.accessTokenExpiresAt }, { status: result.status });
    response.headers.append("Set-Cookie", refreshCookie(tokens.refreshToken));
    return response;
  }

  const accessHeader = request.headers.get("authorization") ?? "";
  let tokenResult: Response | null = accessHeader ? await forward("logout", optionsFor(accessHeader)) : null;
  if (!accessHeader || tokenResult?.status === 401) {
    const rotated = await forward("refresh", optionsFor(""));
    if (rotated?.ok) {
      const tokens = await parseResponse(rotated) as unknown as BackendTokens;
      tokenResult = await forward("logout", optionsFor(`Bearer ${tokens.accessToken}`, tokens.refreshToken));
    } else if (!tokenResult && rotated) tokenResult = rotated;
  }
  const response = tokenResult
    ? new NextResponse(tokenResult.status === 204 ? null : JSON.stringify(await parseResponse(tokenResult)), {
      status: tokenResult.status,
      headers: tokenResult.status === 204 ? undefined : { "Content-Type": "application/json" },
    })
    : new NextResponse(null, { status: 204 });
  response.headers.append("Set-Cookie", refreshCookie("", 0));
  return response;
}
