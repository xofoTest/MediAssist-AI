import type { AIResponse, ApiEnvelope, AuthTokens, ChatExchange, Conversation, Message, Page, SymptomAnalysis, SymptomEntry, SymptomSession, User } from "./types";

const API_BASE = (process.env.NEXT_PUBLIC_API_BASE_URL ?? "http://localhost:5000").replace(/\/$/, "");
type ErrorBody = { error?: { message?: string }; errors?: string[] };
export class ApiError extends Error {
  constructor(message: string, public readonly status: number) { super(message); this.name = "ApiError"; }
}

function stored(key: string) { return typeof window === "undefined" ? null : window.sessionStorage.getItem(key); }
function saveTokens(tokens: AuthTokens) {
  window.sessionStorage.setItem("mediassist.access", tokens.accessToken);
  window.sessionStorage.setItem("mediassist.refresh", tokens.refreshToken);
}
export function clearSession() {
  if (typeof window !== "undefined") {
    window.sessionStorage.removeItem("mediassist.access");
    window.sessionStorage.removeItem("mediassist.refresh");
  }
}

async function request<T>(path: string, init: RequestInit = {}, authenticated = true, canRefresh = true): Promise<T> {
  const headers = new Headers(init.headers);
  if (init.body && !headers.has("Content-Type")) headers.set("Content-Type", "application/json");
  const token = authenticated ? stored("mediassist.access") : null;
  if (token) headers.set("Authorization", `Bearer ${token}`);
  let response: Response;
  try { response = await fetch(`${API_BASE}/api/v1${path}`, { ...init, headers }); }
  catch { throw new ApiError("Unable to reach MediAssist right now. Check your connection and try again.", 0); }

  if (response.status === 401 && authenticated && canRefresh) {
    const refreshToken = stored("mediassist.refresh");
    if (refreshToken) {
      try {
        const refreshResponse = await fetch(`${API_BASE}/api/v1/auth/refresh`, {
          method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify({ refreshToken }),
        });
        if (refreshResponse.ok) {
          saveTokens(await refreshResponse.json() as AuthTokens);
          return request<T>(path, init, authenticated, false);
        }
      } catch { /* Treat refresh failures as a signed-out session. */ }
    }
    clearSession();
  }

  if (!response.ok) {
    let body: ErrorBody = {};
    try { body = await response.json() as ErrorBody; } catch { /* response may have no body */ }
    const fallback = response.status === 401 ? "Your session has ended. Please sign in again." : "Something went wrong. Please try again.";
    throw new ApiError(body.error?.message ?? body.errors?.join(", ") ?? fallback, response.status);
  }
  if (response.status === 204) return undefined as T;
  return response.json() as Promise<T>;
}

const json = (method: string, value?: unknown): RequestInit => ({ method, ...(value === undefined ? {} : { body: JSON.stringify(value) }) });
export const api = {
  async register(email: string, password: string) {
    const tokens = await request<AuthTokens>("/auth/register", json("POST", { email, password }), false);
    saveTokens(tokens); return tokens;
  },
  async login(email: string, password: string) {
    const tokens = await request<AuthTokens>("/auth/login", json("POST", { email, password }), false);
    saveTokens(tokens); return tokens;
  },
  me: () => request<User>("/auth/me"),
  async logout() {
    const refreshToken = stored("mediassist.refresh");
    try { if (refreshToken) await request<void>("/auth/logout", json("POST", { refreshToken })); }
    finally { clearSession(); }
  },
  conversations: async () => (await request<ApiEnvelope<Page<Conversation>>>("/chat/conversations?page=1&pageSize=100")).data,
  conversation: async (id: string) => (await request<ApiEnvelope<Conversation>>(`/chat/conversations/${id}`)).data,
  updateConversation: async (id: string, title: string) => (await request<ApiEnvelope<Conversation>>(`/chat/conversations/${id}`, json("PATCH", { title }))).data,
  createConversation: async () => (await request<ApiEnvelope<Conversation>>("/chat/conversations", json("POST", {}))).data,
  messages: async (id: string) => (await request<ApiEnvelope<Page<Message>>>(`/chat/conversations/${id}/messages?page=1&pageSize=100`)).data.items,
  sendMessage: async (id: string, text: string) => (await request<ApiEnvelope<ChatExchange>>(`/chat/conversations/${id}/messages`, json("POST", { text }))).data,
  deleteConversation: (id: string) => request<ApiEnvelope<boolean>>(`/chat/conversations/${id}`, json("DELETE")),
  symptomSessions: async () => (await request<ApiEnvelope<Page<SymptomSession>>>("/symptoms/sessions?page=1&pageSize=100")).data,
  symptomSession: async (id: string) => (await request<ApiEnvelope<SymptomSession>>(`/symptoms/sessions/${id}`)).data,
  createSymptomSession: async () => (await request<ApiEnvelope<SymptomSession>>("/symptoms/sessions", json("POST"))).data,
  addSymptom: async (id: string, value: { symptomName: string; duration: string; severity: number; description: string }) => (await request<ApiEnvelope<SymptomEntry>>(`/symptoms/sessions/${id}/entries`, json("POST", value))).data,
  analyzeSymptoms: async (id: string) => (await request<ApiEnvelope<SymptomAnalysis>>(`/symptoms/sessions/${id}/analyze`, json("POST"))).data,
  deleteSymptomSession: (id: string) => request<ApiEnvelope<boolean>>(`/symptoms/sessions/${id}`, json("DELETE")),
};

export function formatDate(value: string) {
  return new Intl.DateTimeFormat(undefined, { dateStyle: "medium" }).format(new Date(value));
}
export function responseOf(message: Message): AIResponse | undefined { return message.assistantResponse ?? undefined; }
