import type { AIResponse, ApiEnvelope, AuthTokens, ChatExchange, Conversation, Message, Page, SymptomAnalysis, SymptomEntry, SymptomSession, User } from "./types";

const API_BASE = (process.env.NEXT_PUBLIC_API_BASE_URL ?? "http://localhost:5000").replace(/\/$/, "");
type ErrorBody = { error?: { message?: string }; errors?: string[] };
export class ApiError extends Error {
  constructor(message: string, public readonly status: number) { super(message); this.name = "ApiError"; }
}

function storedAccessToken() { return typeof window === "undefined" ? null : window.sessionStorage.getItem("mediassist.access"); }
function saveAccessToken(tokens: AuthTokens) {
  window.sessionStorage.setItem("mediassist.access", tokens.accessToken);
}
export function clearSession() {
  if (typeof window !== "undefined") window.sessionStorage.removeItem("mediassist.access");
}

async function errorFrom(response: Response): Promise<ApiError> {
  let body: ErrorBody = {};
  try { body = await response.json() as ErrorBody; } catch { /* A response may have no body. */ }
  const fallback = response.status === 401 ? "Your session has ended. Please sign in again." : response.status === 0
    ? "Unable to reach MediAssist right now. Check your connection and try again."
    : "Something went wrong. Please try again.";
  return new ApiError(body.error?.message ?? body.errors?.join(", ") ?? fallback, response.status);
}

let refreshInFlight: Promise<AuthTokens | null> | null = null;
async function refreshAccessToken(): Promise<AuthTokens | null> {
  if (!refreshInFlight) {
    refreshInFlight = (async () => {
      try {
        const response = await fetch("/api/auth/refresh", { method: "POST", credentials: "same-origin" });
        if (!response.ok) { clearSession(); return null; }
        const tokens = await response.json() as AuthTokens;
        saveAccessToken(tokens);
        return tokens;
      } catch {
        clearSession();
        return null;
      } finally {
        refreshInFlight = null;
      }
    })();
  }
  return refreshInFlight;
}

async function request<T>(path: string, init: RequestInit = {}, authenticated = true, canRefresh = true): Promise<T> {
  const headers = new Headers(init.headers);
  if (init.body && !headers.has("Content-Type")) headers.set("Content-Type", "application/json");
  let token = authenticated ? storedAccessToken() : null;
  if (authenticated && !token && canRefresh) {
    token = (await refreshAccessToken())?.accessToken ?? null;
    if (!token) throw new ApiError("Your session has ended. Please sign in again.", 401);
  }
  if (token) headers.set("Authorization", `Bearer ${token}`);
  let response: Response;
  try { response = await fetch(`${API_BASE}/api/v1${path}`, { ...init, headers }); }
  catch (error) {
    if (init.signal?.aborted) throw error;
    throw new ApiError("Unable to reach MediAssist right now. Check your connection and try again.", 0);
  }

  if (response.status === 401 && authenticated && canRefresh) {
    const refreshed = await refreshAccessToken();
    if (refreshed) return request<T>(path, init, authenticated, false);
    clearSession();
  }
  if (!response.ok) throw await errorFrom(response);
  if (response.status === 204) return undefined as T;
  return response.json() as Promise<T>;
}

async function authAction(path: "login" | "register", email: string, password: string): Promise<AuthTokens> {
  let response: Response;
  try {
    response = await fetch(`/api/auth/${path}`, {
      method: "POST", credentials: "same-origin", headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ email, password }),
    });
  } catch { throw new ApiError("Unable to reach MediAssist right now. Check your connection and try again.", 0); }
  if (!response.ok) throw await errorFrom(response);
  const tokens = await response.json() as AuthTokens;
  saveAccessToken(tokens);
  return tokens;
}

const json = (method: string, value?: unknown): RequestInit => ({ method, ...(value === undefined ? {} : { body: JSON.stringify(value) }) });
export const api = {
  register: (email: string, password: string) => authAction("register", email, password),
  login: (email: string, password: string) => authAction("login", email, password),
  me: () => request<User>("/auth/me"),
  async logout() {
    const headers = new Headers();
    const accessToken = storedAccessToken();
    if (accessToken) headers.set("Authorization", `Bearer ${accessToken}`);
    try {
      const response = await fetch("/api/auth/logout", { method: "POST", credentials: "same-origin", headers });
      if (!response.ok) throw await errorFrom(response);
    } catch (error) {
      if (error instanceof ApiError) throw error;
      throw new ApiError("Unable to reach MediAssist right now. Check your connection and try again.", 0);
    } finally { clearSession(); }
  },
  conversations: async (signal?: AbortSignal) => (await request<ApiEnvelope<Page<Conversation>>>("/chat/conversations?page=1&pageSize=100", { signal })).data,
  conversation: async (id: string, signal?: AbortSignal) => (await request<ApiEnvelope<Conversation>>(`/chat/conversations/${id}`, { signal })).data,
  updateConversation: async (id: string, title: string) => (await request<ApiEnvelope<Conversation>>(`/chat/conversations/${id}`, json("PATCH", { title }))).data,
  createConversation: async () => (await request<ApiEnvelope<Conversation>>("/chat/conversations", json("POST", {}))).data,
  messages: async (id: string, signal?: AbortSignal) => (await request<ApiEnvelope<Page<Message>>>(`/chat/conversations/${id}/messages?page=1&pageSize=100`, { signal })).data.items,
  sendMessage: async (id: string, text: string) => (await request<ApiEnvelope<ChatExchange>>(`/chat/conversations/${id}/messages`, json("POST", { text }))).data,
  deleteConversation: (id: string) => request<ApiEnvelope<boolean>>(`/chat/conversations/${id}`, json("DELETE")),
  symptomSessions: async (signal?: AbortSignal) => (await request<ApiEnvelope<Page<SymptomSession>>>("/symptoms/sessions?page=1&pageSize=100", { signal })).data,
  symptomSession: async (id: string, signal?: AbortSignal) => (await request<ApiEnvelope<SymptomSession>>(`/symptoms/sessions/${id}`, { signal })).data,
  createSymptomSession: async () => (await request<ApiEnvelope<SymptomSession>>("/symptoms/sessions", json("POST"))).data,
  addSymptom: async (id: string, value: { symptomName: string; duration: string; severity: number; description: string }) => (await request<ApiEnvelope<SymptomEntry>>(`/symptoms/sessions/${id}/entries`, json("POST", value))).data,
  analyzeSymptoms: async (id: string) => (await request<ApiEnvelope<SymptomAnalysis>>(`/symptoms/sessions/${id}/analyze`, json("POST"))).data,
  deleteSymptomSession: (id: string) => request<ApiEnvelope<boolean>>(`/symptoms/sessions/${id}`, json("DELETE")),
};

export function formatDate(value: string) {
  const date = new Date(value);
  return Number.isNaN(date.getTime()) ? "Date unavailable" : new Intl.DateTimeFormat(undefined, { dateStyle: "medium" }).format(date);
}
export function responseOf(message: Message): AIResponse | undefined { return message.assistantResponse ?? undefined; }
