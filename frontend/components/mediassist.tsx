"use client";

import Link from "next/link";
import { usePathname, useRouter, useSearchParams } from "next/navigation";
import { FormEvent, ReactNode, useCallback, useEffect, useRef, useState } from "react";
import { api, ApiError, clearSession, formatDate } from "@/lib/api";
import type { AIResponse, Conversation, Message, SymptomSession, User } from "@/lib/types";
import { validateLogin, validateRegistration } from "@/lib/validation.mjs";

const nav = [
  { href: "/dashboard", label: "Overview", icon: "⌂" },
  { href: "/chat", label: "AI chat", icon: "◌" },
  { href: "/symptoms", label: "Symptom checker", icon: "＋" },
  { href: "/history", label: "Health history", icon: "↗" },
];

export function Brand({ footer = false }: { footer?: boolean }) {
  return <Link className={`brand${footer ? " footer-brand" : ""}`} href="/" aria-label="MediAssist AI home"><span className="brand-mark" aria-hidden="true"><i /><i /></span><span className="brand-name">MediAssist<span>AI</span></span></Link>;
}

export function MedicalDisclaimer({ compact = false }: { compact?: boolean }) {
  return <div className={compact ? "sidebar-disclaimer" : "medical-note"}>
    {!compact && <span className="note-shield" aria-hidden="true">✳</span>}
    <p>{compact ? "General information only · Not medical advice" : <><strong>A gentle reminder</strong> MediAssist AI shares general health information, not a diagnosis. Always consult a qualified health professional about your care.</>}</p>
    {!compact && <Link href="/">Learn more</Link>}
  </div>;
}

export function AppSidebar({ user, onSignOut, children }: { user: User; onSignOut: () => void; children: ReactNode }) {
  const pathname = usePathname();
  const [menuOpen, setMenuOpen] = useState(false);
  return <div className={`app-shell app-page${menuOpen ? " menu-open" : ""}`}>
    <aside className="app-sidebar">
      <Brand /><p className="nav-caption">YOUR SPACE</p>
      <nav className="app-nav" aria-label="Application navigation">{nav.map(item => <Link key={item.href} className={`nav-link${pathname === item.href ? " active" : ""}`} href={item.href} onClick={() => setMenuOpen(false)}><span aria-hidden="true">{item.icon}</span>{item.label}</Link>)}</nav>
      <div className="sidebar-bottom"><div className="sidebar-help"><span className="help-icon">✳</span><strong>Here for a clearer next step?</strong><p>Ask a question or reflect on a symptom, whenever you’re ready.</p><Link href="/chat">Start a conversation <span>→</span></Link></div><MedicalDisclaimer compact /></div>
    </aside>
    <main className="app-main"><AppHeader user={user} onSignOut={onSignOut} menuOpen={menuOpen} onMenuToggle={() => setMenuOpen(!menuOpen)} />{children}</main>
  </div>;
}
export function AppHeader({ user, onSignOut, menuOpen, onMenuToggle }: { user: User; onSignOut: () => void; menuOpen: boolean; onMenuToggle: () => void }) {
  const initials = user.userName.split(/[\s@._-]+/).filter(Boolean).slice(0, 2).map(part => part[0].toUpperCase()).join("") || "MA";
  return <header className="app-topbar"><button className="mobile-menu" type="button" aria-label="Open navigation" aria-expanded={menuOpen} onClick={onMenuToggle}>☰</button><span className="topbar-context">Your health space</span><div className="topbar-user"><span className="user-avatar" aria-hidden="true">{initials}</span><span>{user.userName || user.email}</span><button className="signout-link" type="button" onClick={onSignOut}>Sign out</button></div></header>;
}
function PageFrame({ children, className = "" }: { children: ReactNode; className?: string }) { return <div className={`page-content ${className}`}>{children}</div>; }
export function LoadingState({ label = "Loading your health space…" }: { label?: string }) { return <div className="loading-state" role="status"><span className="loading-spinner" />{label}</div>; }
export function ErrorMessage({ message, onRetry }: { message: string; onRetry?: () => void }) { return <div className="error-message" role="alert"><span>{message}</span>{onRetry && <button className="quiet-link" onClick={onRetry}>Try again</button>}</div>; }
export function EmergencyAlert() { return <div className="emergency-alert" role="note"><span className="alert-icon">!</span><p><strong>Need urgent help?</strong> If you may be experiencing a medical emergency, seek help now; in India call <b>112</b>, elsewhere call your local emergency number. This service is not monitored, and automated warnings may miss emergencies.</p></div>; }
function protectError(error: unknown) { return error instanceof ApiError ? error.message : "Something went wrong. Please try again."; }

export function ProtectedPage({ children }: { children: (user: User) => ReactNode }) {
  const router = useRouter();
  const [user, setUser] = useState<User | null>(null);
  const [error, setError] = useState("");
  const load = useCallback(async () => {
    setError("");
    try { setUser(await api.me()); }
    catch (reason) {
      if (reason instanceof ApiError && reason.status === 401) { clearSession(); router.replace("/login"); return; }
      setError(protectError(reason));
    }
  }, [router]);
  useEffect(() => { void load(); }, [load]);
  const signOut = async () => { try { await api.logout(); } catch { /* Clear local access and return to sign-in even if the proxy is unavailable. */ } finally { clearSession(); router.replace("/login"); } };
  if (error) return <div className="protected-error"><ErrorMessage message={error} onRetry={() => void load()} /></div>;
  if (!user) return <LoadingState />;
  return <AppSidebar user={user} onSignOut={() => void signOut()}>{children(user)}</AppSidebar>;
}

export function LandingPage() {
  return <div className="landing-page"><header className="site-header"><Brand /><nav className="site-nav" aria-label="Main navigation"><a href="#how-it-helps">How it helps</a><Link href="/login">Sign in</Link><Link className="button button-primary button-small" href="/register">Get started <span aria-hidden="true">↗</span></Link></nav></header>
    <main><section className="landing-hero content-width"><div className="hero-copy"><p className="eyebrow"><span className="eyebrow-line" />A thoughtful start to better health information</p><h1>A clearer path to<br /><em>health answers.</em></h1><p className="hero-description">Understand what your body may be telling you. Get clear, compassionate health information and guidance on what to do next.</p><div className="hero-actions"><Link className="button button-primary" href="/register">Get started <span>↗</span></Link><Link className="text-action" href="/login">I already have an account <span>→</span></Link></div><p className="hero-note"><span className="note-check">✓</span> Private by design <span className="note-separator">·</span> Here when you need a clearer next step</p></div><aside className="hero-visual" aria-label="A calm, supportive health assistant"><div className="visual-glow" /><div className="visual-ring ring-one" /><div className="visual-ring ring-two" /><div className="assistant-card"><div className="assistant-card-top"><span className="assistant-icon">✳</span><span className="status-pill"><i />Ready to help</span></div><p className="assistant-kicker">YOUR HEALTH, IN CONTEXT</p><h2>Start with what<br />you’re feeling.</h2><p className="assistant-copy">A calm place to ask questions and explore your next step.</p><div className="prompt-chip"><span>✦</span> “I’ve had a headache since yesterday…”</div></div><div className="visual-caption"><span className="caption-rule" />Thoughtful guidance, one question at a time</div></aside></section>
    <section className="feature-section" id="how-it-helps"><div className="content-width"><div className="section-heading"><div><p className="eyebrow">A little more clarity</p><h2>Support for your next<br /><em>health decision.</em></h2></div><p className="section-intro">Make space to understand your concerns, ask follow-up questions, and keep the details that matter together.</p></div><div className="feature-grid"><Feature icon="◌" index="01 / ASK" title="Talk it through" text="Get clear explanations for everyday health questions in a conversational space." href="/chat" link="Explore AI chat" /><Feature icon="＋" index="02 / REFLECT" title="Check your symptoms" text="Describe what’s going on and receive general information about possible next steps." href="/symptoms" link="Try symptom checker" /><Feature icon="↗" index="03 / REMEMBER" title="Keep your history" text="Return to previous conversations and symptom sessions when you need them." href="/history" link="View health history" /></div><div className="trust-note"><span className="trust-symbol">✳</span><p><strong>A note on your care</strong><br />MediAssist AI provides general health information, not a diagnosis or a substitute for professional medical advice.</p><Link href="/register">Begin with care <span>↗</span></Link></div></div></section></main><footer className="site-footer content-width"><Brand footer /><span>Health information, made clearer <b>/</b> Not medical advice</span></footer></div>;
}
function Feature({ icon, index, title, text, href, link }: { icon: string; index: string; title: string; text: string; href: string; link: string }) { return <article className="feature-card"><span className={`feature-icon ${index.includes("REFLECT") ? "icon-check" : index.includes("REMEMBER") ? "icon-history" : "icon-chat"}`}>{icon}</span><p className="card-index">{index}</p><h3>{title}</h3><p>{text}</p><Link href={href} className="card-link">{link} <span>→</span></Link></article>; }

export function AuthPage({ mode }: { mode: "login" | "register" }) {
  const router = useRouter(); const isRegister = mode === "register";
  const [email, setEmail] = useState(""); const [password, setPassword] = useState(""); const [confirm, setConfirm] = useState("");
  const [error, setError] = useState(""); const [busy, setBusy] = useState(false);
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault(); setError("");
    const validation = isRegister ? validateRegistration(email, password, confirm) : validateLogin(email, password);
    if (validation) { setError(validation); return; }
    setBusy(true);
    try { if (isRegister) await api.register(email.trim(), password); else await api.login(email.trim(), password); router.replace("/dashboard"); }
    catch (reason) { setError(protectError(reason)); } finally { setBusy(false); }
  }
  return <div className="auth-page"><header className="auth-header"><Brand /><Link className="back-link" href="/">← <span>Back to home</span></Link></header><main className="auth-layout"><section className="auth-intro"><p className="eyebrow">{isRegister ? "A more considered way to ask" : "Welcome back"}</p><h1>{isRegister ? <>Make room for<br /><em>more clarity.</em></> : <>Your health story,<br /><em>in one place.</em></>}</h1><p>{isRegister ? "Your health questions deserve a thoughtful place to start. Create an account to begin your MediAssist experience." : "Pick up where you left off. Your conversations and symptom reflections are ready when you are."}</p><div className="auth-quote"><span>{isRegister ? "“" : "✳"}</span><p>{isRegister ? "Clear information can make the next step feel a little easier." : "Start with what’s on your mind today. We’ll take it one step at a time."}</p></div><p className="auth-disclaimer">{isRegister ? "General health information only. Not a diagnosis or a replacement for professional care." : "For emergencies, contact local emergency services. This service is not monitored for urgent needs."}</p></section><section className="auth-card"><div className="auth-card-heading"><span className="form-step">YOUR ACCOUNT <span>·</span> {isRegister ? "01" : "02"}</span><h2>{isRegister ? "Create your account" : "Sign in to MediAssist"}</h2><p>{isRegister ? "Start with your email and a secure password." : "Enter your account details to continue."}</p></div><form onSubmit={submit} noValidate><label className="field-label" htmlFor="auth-email">Email address</label><input id="auth-email" type="email" autoComplete="email" required value={email} onChange={event => setEmail(event.target.value)} placeholder="you@example.com" /><label className="field-label" htmlFor="auth-password">Password</label><input id="auth-password" type="password" autoComplete={isRegister ? "new-password" : "current-password"} required minLength={isRegister ? 12 : undefined} value={password} onChange={event => setPassword(event.target.value)} placeholder={isRegister ? "At least 12 characters" : "Your password"} />{isRegister && <><p className="field-hint">Use at least 12 characters.</p><label className="field-label" htmlFor="auth-confirm">Confirm password</label><input id="auth-confirm" type="password" autoComplete="new-password" required value={confirm} onChange={event => setConfirm(event.target.value)} placeholder="Enter your password again" /></>}{error && <p className="form-message is-error" role="alert">{error}</p>}<button className="button button-primary button-full" type="submit" disabled={busy}>{busy ? "Please wait…" : isRegister ? "Create account" : "Sign in"} <span>→</span></button></form><p className="auth-switch">{isRegister ? "Already have an account?" : "New to MediAssist AI?"} <Link href={isRegister ? "/login" : "/register"}>{isRegister ? "Sign in" : "Create an account"}</Link></p><p className="legal-note">{isRegister ? "By continuing, you agree to use MediAssist AI for general information, not emergency care." : "Your health information is personal. Sign in only on a device you trust."}</p></section></main><footer className="auth-footer"><span>© MediAssist AI</span><span>Health information, made clearer <b>/</b> Not medical advice</span></footer></div>;
}

export function DashboardPage() {
  return <ProtectedPage>{() => <PageFrame><div className="welcome-row"><div><p className="eyebrow">YOUR OVERVIEW</p><h1>Welcome to your health space<span className="title-period">.</span></h1><p className="welcome-copy">Take a moment for the questions on your mind today.</p></div><Link className="button button-primary" href="/chat">Start a conversation <span>→</span></Link></div><div className="quick-start-grid"><Link className="quick-card quick-card-chat" href="/chat"><span className="quick-card-icon">◌</span><span className="quick-card-label">ASK A QUESTION</span><h2>Talk it through</h2><p>Explore a health question with clear, thoughtful information.</p><span className="quick-arrow">Start a chat <b>↗</b></span><span className="quick-ornament">✳</span></Link><Link className="quick-card quick-card-symptoms" href="/symptoms"><span className="quick-card-icon">＋</span><span className="quick-card-label">CHECK IN</span><h2>Understand a symptom</h2><p>Share what you’re experiencing and get general guidance.</p><span className="quick-arrow">Check symptoms <b>↗</b></span><span className="quick-ornament">＋</span></Link></div><RecentActivity /><MedicalDisclaimer /></PageFrame>}</ProtectedPage>;
}
function RecentActivity() {
  const [conversations, setConversations] = useState<Conversation[]>([]); const [sessions, setSessions] = useState<SymptomSession[]>([]); const [loading, setLoading] = useState(true); const [error, setError] = useState("");
  useEffect(() => {
    const controller = new AbortController();
    Promise.all([api.conversations(controller.signal), api.symptomSessions(controller.signal)]).then(async ([chats, symptoms]) => {
      const detailed = await Promise.all(symptoms.items.map(item => api.symptomSession(item.id, controller.signal).catch(reason => { if (controller.signal.aborted) throw reason; return item; })));
      if (!controller.signal.aborted) { setConversations(chats.items); setSessions(detailed); }
    }).catch(reason => { if (!controller.signal.aborted) setError(protectError(reason)); }).finally(() => { if (!controller.signal.aborted) setLoading(false); });
    return () => controller.abort();
  }, []);
  const recent = [...conversations.map(item => ({ title: item.title, date: item.updatedAt, href: `/chat?conversation=${item.id}`, type: "Conversation" })), ...sessions.map(item => ({ title: item.entries?.[0]?.symptomName || "Symptom check", date: item.updatedAt, href: `/symptoms?session=${item.id}`, type: "Symptom check" }))].sort((a, b) => Date.parse(b.date) - Date.parse(a.date)).slice(0, 3);
  return <section className="dashboard-section"><div className="section-title-row"><div><p className="eyebrow">PICK UP WHERE YOU LEFT OFF</p><h2>Recent activity</h2></div><Link className="quiet-link" href="/history">View health history <span>→</span></Link></div>{loading ? <LoadingState label="Loading recent activity…" /> : error ? <ErrorMessage message={error} /> : recent.length ? <div className="recent-list">{recent.map(row => <Link className="recent-row" href={row.href} key={row.href}><span className="recent-icon">{row.type === "Conversation" ? "◌" : "＋"}</span><span className="recent-main"><strong>{row.title}</strong><small>{row.type} · {formatDate(row.date)}</small></span><span className="recent-tag">{row.type}</span><span className="row-chevron">→</span></Link>)}</div> : <div className="empty-panel">Your saved conversations and symptom check-ins will appear here. <Link href="/chat">Start a conversation</Link></div>}</section>;
}

export function ChatPage() {
  return <ProtectedPage>{() => <ChatExperience />}</ProtectedPage>;
}
function ChatExperience() {
  const router = useRouter(); const params = useSearchParams(); const selectedId = params.get("conversation");
  const [conversations, setConversations] = useState<Conversation[]>([]); const [messages, setMessages] = useState<Message[]>([]); const [draft, setDraft] = useState(""); const [loading, setLoading] = useState(true); const [sending, setSending] = useState(false); const [error, setError] = useState(""); const sendingLock = useRef(false);
  const refreshList = useCallback(async () => { setConversations((await api.conversations()).items); }, []);
  useEffect(() => { void refreshList().catch(reason => setError(protectError(reason))); }, [refreshList]);
  useEffect(() => {
    let active = true;
    const controller = new AbortController();
    async function load() {
      setLoading(true); setError("");
      try {
        let id = selectedId;
        if (!id) { const created = await api.createConversation(); id = created.id; router.replace(`/chat?conversation=${id}`); await refreshList(); }
        await api.conversation(id, controller.signal);
        const history = await api.messages(id, controller.signal);
        if (active) setMessages(history);
      } catch (reason) { if (active && !controller.signal.aborted) setError(protectError(reason)); }
      finally { if (active) setLoading(false); }
    }
    void load(); return () => { active = false; controller.abort(); };
  }, [selectedId, refreshList, router]);
  async function newConversation() {
    setError(""); setLoading(true);
    try { const created = await api.createConversation(); await refreshList(); router.push(`/chat?conversation=${created.id}`); }
    catch (reason) { setError(protectError(reason)); setLoading(false); }
  }
  async function send(event: FormEvent<HTMLFormElement>, text = draft) {
    event.preventDefault(); const trimmed = text.trim(); if (!trimmed || sendingLock.current) return;
    sendingLock.current = true; setSending(true); setError("");
    try {
      let id = selectedId;
      if (!id) { const created = await api.createConversation(); id = created.id; router.replace(`/chat?conversation=${id}`); }
      const exchange = await api.sendMessage(id, trimmed);
      setMessages(previous => [...previous, exchange.userMessage, exchange.assistantMessage]); setDraft("");
      if (messages.length === 0) {
        try { await api.updateConversation(id, trimmed.slice(0, 60)); } catch { /* The message is already saved; keep its response visible. */ }
      }
      try { await refreshList(); } catch { /* The conversation remains saved and will reload on navigation. */ }
    } catch (reason) { setError(protectError(reason)); }
    finally { sendingLock.current = false; setSending(false); }
  }
  return <PageFrame className="chat-page-content"><div className="chat-heading"><div><p className="eyebrow">A PRIVATE SPACE TO ASK</p><h1>Let’s talk it through.</h1></div><button className="button button-outline" type="button" onClick={() => void newConversation()} disabled={loading}>＋ New conversation</button></div><EmergencyAlert />{error && <ErrorMessage message={error} />}<div className="chat-layout"><ConversationList conversations={conversations} selectedId={selectedId} /><ChatWindow><div className="chat-window-head"><span className="assistant-avatar">✳</span><div><strong>MediAssist AI</strong><small><i />Ready to help</small></div></div><div className="chat-messages" aria-live="polite">{loading ? <LoadingState label="Loading conversation…" /> : messages.length ? messages.map(message => <ChatMessage key={message.id} message={message} onSuggestion={text => { setDraft(text); const form = document.getElementById("chat-form") as HTMLFormElement | null; if (form) void send({ preventDefault() {} } as FormEvent<HTMLFormElement>, text); }} />) : <div className="empty-chat"><span className="assistant-avatar">✳</span><p>Hi. What would you like to understand today? Ask a health question to get started.</p><div className="suggestions">{["What can I do to get better sleep?", "How can I prepare for a checkup?", "What questions should I ask my pharmacist?"].map(prompt => <button key={prompt} type="button" onClick={() => setDraft(prompt)}>{prompt} <span>↗</span></button>)}</div></div>}{sending && <div className="typing-indicator" role="status">MediAssist is preparing a response…</div>}</div><ChatInput draft={draft} onChange={setDraft} onSend={event => void send(event)} sending={sending} /></ChatWindow></div></PageFrame>;
}
export function ConversationList({ conversations, selectedId }: { conversations: Conversation[]; selectedId: string | null }) {
  return <aside className="conversation-panel"><div className="conversation-panel-head"><strong>Recent conversations</strong><span>{conversations.length}</span></div>{conversations.map(item => <Link key={item.id} className={`conversation-item${item.id === selectedId ? " selected" : ""}`} href={`/chat?conversation=${item.id}`}><span className="conversation-dot" /><span><strong>{item.title}</strong><small>{formatDate(item.updatedAt)}</small></span></Link>)}{!conversations.length && <p className="empty-small">Your conversations will appear here.</p>}<Link className="conversation-all" href="/history">See all history <span>→</span></Link></aside>;
}
export function ChatWindow({ children }: { children: ReactNode }) { return <section className="chat-window" aria-label="Conversation">{children}</section>; }
export function ChatInput({ draft, onChange, onSend, sending }: { draft: string; onChange: (value: string) => void; onSend: (event: FormEvent<HTMLFormElement>) => void; sending: boolean }) {
  return <form id="chat-form" className="chat-composer" onSubmit={onSend}><label className="sr-only" htmlFor="chat-message">Your message</label><textarea id="chat-message" rows={2} maxLength={2000} placeholder="Ask a health question…" value={draft} onChange={event => onChange(event.target.value)} required /><div className="composer-footer"><span>General information only · Not medical advice</span><span className="character-count">{draft.length.toLocaleString()} / 2,000</span><button className="send-button" type="submit" aria-label="Send message" disabled={sending || !draft.trim()}>↑</button></div></form>;
}

function ChatMessage({ message, onSuggestion }: { message: Message; onSuggestion: (text: string) => void }) {
  const isUser = message.role.toLowerCase() === "user"; const response = message.assistantResponse;
  return <div className={`message-row ${isUser ? "user-message" : "assistant-message"}`}>{!isUser && <span className="message-avatar">✳</span>}<div className="message-content"><span className="message-author">{isUser ? "You" : "MediAssist AI"}<time>{new Date(message.createdAt).toLocaleTimeString([], { hour: "numeric", minute: "2-digit" })}</time></span><div className="message-bubble">{message.text}</div>{response && <ResponseDetails response={response} onSuggestion={onSuggestion} />}</div>{isUser && <span className="user-avatar message-user-avatar">You</span>}</div>;
}
function ResponseDetails({ response, onSuggestion }: { response: AIResponse; onSuggestion?: (text: string) => void }) {
  return <>{response.emergencyWarning && <div className="emergency-response" role="alert"><span className="alert-icon">!</span><div><strong>Emergency warning</strong><p>{response.professionalCareGuidance}</p><small>{response.uncertaintyMessage} In India, call 112 for emergency services.</small></div></div>}<div className="response-details"><strong>Possible next steps</strong><p>{response.professionalCareGuidance || response.careGuidance}</p><strong>Important uncertainty</strong><p>{response.uncertaintyMessage}</p>{response.warningSigns.length > 0 && <><strong>Warning signs to watch for</strong><ul>{response.warningSigns.map((item, index) => <li key={index}>{item}</li>)}</ul></>}<p>{response.limitations}</p><p className="response-disclaimer">{response.disclaimer}</p></div>{Boolean(onSuggestion && response.followUpQuestions.length) && <div className="followup-card"><strong>Questions you could explore</strong>{response.followUpQuestions.map(item => <button key={item} type="button" onClick={() => onSuggestion?.(item)}>{item} <span>↗</span></button>)}</div>}{response.emergency && <EmergencyAlert />}</>;
}

export function SymptomsPage() { return <ProtectedPage>{() => <SymptomExperience />}</ProtectedPage>; }
export function SymptomForm({ children }: { children: ReactNode }) { return <section className="form-card">{children}</section>; }
function SymptomExperience() {
  const params = useSearchParams(); const sessionId = params.get("session");
  const [symptom, setSymptom] = useState(""); const [duration, setDuration] = useState(""); const [severity, setSeverity] = useState(4); const [details, setDetails] = useState("");
  const [result, setResult] = useState<AIResponse | null>(null); const [loading, setLoading] = useState(false); const [error, setError] = useState(""); const submissionLock = useRef(false);
  useEffect(() => {
    if (!sessionId) return;
    const controller = new AbortController();
    api.symptomSession(sessionId, controller.signal).then(session => {
      if (controller.signal.aborted) return;
      const entry = session.entries[0];
      if (entry) { setSymptom(entry.symptomName); setDuration(entry.duration); setSeverity(entry.severity); setDetails(entry.description); }
      const latest = session.analyses?.at(-1); if (latest) setResult(latest.analysis);
    }).catch(reason => { if (!controller.signal.aborted) setError(protectError(reason)); });
    return () => controller.abort();
  }, [sessionId]);
  async function submit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (submissionLock.current) return;
    setError("");
    if (!symptom.trim() || !duration.trim()) { setError("Enter a symptom and choose how long it has been happening."); return; }
    submissionLock.current = true; setResult(null); setLoading(true);
    try {
      const session = await api.createSymptomSession();
      await api.addSymptom(session.id, { symptomName: symptom.trim(), duration, severity, description: details.trim() });
      const analysis = await api.analyzeSymptoms(session.id); setResult(analysis.analysis); window.history.replaceState(null, "", `/symptoms?session=${session.id}`);
    } catch (reason) { setError(protectError(reason)); }
    finally { submissionLock.current = false; setLoading(false); }
  }
  return <PageFrame><div className="page-intro-row"><div><p className="eyebrow">A MOMENT TO CHECK IN</p><h1>What are you feeling?</h1><p className="welcome-copy">Share a little context to receive general information and possible next steps.</p></div><Link href="/history" className="quiet-link">View past checks <span>→</span></Link></div><div className="symptom-layout"><SymptomForm><div className="form-card-heading"><span className="form-icon">＋</span><div><h2>Tell us what’s going on</h2><p>Share one symptom at a time. You can add more context below.</p></div></div><form onSubmit={event => void submit(event)}><label className="field-label" htmlFor="symptom-name">What symptom are you experiencing?</label><input id="symptom-name" type="text" maxLength={200} required value={symptom} onChange={event => setSymptom(event.target.value)} placeholder="For example, a headache" /><div className="form-two-col"><div><label className="field-label" htmlFor="symptom-duration">How long has it been happening?</label><select id="symptom-duration" required value={duration} onChange={event => setDuration(event.target.value)}><option value="">Choose a duration</option><option>Less than a day</option><option>1–3 days</option><option>4–7 days</option><option>More than a week</option><option>On and off for a while</option></select></div><div><label className="field-label" htmlFor="symptom-severity">How intense does it feel?</label><div className="range-row"><span>Mild</span><input id="symptom-severity" type="range" min={1} max={10} value={severity} onChange={event => setSeverity(Number(event.target.value))} /><output>{severity}</output><span>Severe</span></div></div></div><label className="field-label" htmlFor="symptom-details">Anything else that might help us understand?</label><textarea id="symptom-details" rows={4} maxLength={2000} value={details} onChange={event => setDetails(event.target.value)} placeholder="What were you doing when it started? Does anything make it feel better or worse?" /><p className="field-hint">Avoid sharing identifying information. Your description helps add context.</p>{error && <ErrorMessage message={error} />}<button className="button button-primary" type="submit" disabled={loading}>{loading ? "Reviewing…" : "Review my symptoms"} <span>→</span></button></form></SymptomForm><aside className="symptom-aside"><div className="side-info-card"><span className="side-info-icon">✳</span><h2>A careful first step</h2><p>This check-in offers general health information. It cannot diagnose a condition or replace a conversation with a health professional.</p><div className="info-divider" /><strong>When to seek help</strong><p>If symptoms are severe, rapidly worsening, or feel urgent, seek medical care right away. In India, call <b>112</b> for emergency services.</p></div><div className="privacy-note"><span>▣</span><p><strong>Your words matter.</strong> Describe only what you’re comfortable sharing.</p></div></aside></div>{loading && <LoadingState label="Preparing general information…" />}{result && <SymptomResult response={result} />}</PageFrame>;
}
export function SymptomResult({ response }: { response: AIResponse }) {
  return <section className="result-card" aria-live="polite"><div className="result-heading"><span className="result-icon">✳</span><div><p className="eyebrow">YOUR REFLECTION</p><h2>Some general things to consider</h2></div><span className="general-badge">General guidance</span></div>{response.emergencyWarning && <div className="emergency-response" role="alert"><span className="alert-icon">!</span><div><strong>Emergency warning</strong><p>{response.professionalCareGuidance} In India, call 112.</p><small>{response.uncertaintyMessage}</small></div></div>}<div className="uncertainty-note"><span aria-hidden="true">i</span><p><strong>There’s uncertainty here.</strong> {response.uncertaintyMessage}</p></div><p className="result-summary">{response.message}</p><div className="result-columns"><div className="result-column warning-column"><h3>Warning signs to watch for</h3>{response.warningSigns.length ? <ul>{response.warningSigns.map((item, index) => <li key={index}>{item}</li>)}</ul> : <p>Seek care if symptoms become severe, rapidly worsen, or concern you.</p>}</div><div className="result-column"><h3>Possible next steps</h3><p>{response.professionalCareGuidance || response.careGuidance}</p>{response.possibleGeneralExplanations.length > 0 && <ul>{response.possibleGeneralExplanations.map((item, index) => <li key={index}>{item}</li>)}</ul>}</div></div><p className="result-disclaimer">{response.disclaimer} {response.limitations}</p>{response.emergency && !response.emergencyWarning && <EmergencyAlert />}</section>;
}

export function HistoryPage() { return <ProtectedPage>{() => <HistoryExperience />}</ProtectedPage>; }
function HistoryExperience() {
  const [tab, setTab] = useState<"conversations" | "symptoms">("conversations"); const [conversations, setConversations] = useState<Conversation[]>([]); const [sessions, setSessions] = useState<SymptomSession[]>([]); const [loading, setLoading] = useState(true); const [error, setError] = useState("");
  const load = useCallback(async (signal?: AbortSignal) => { setLoading(true); setError(""); try { const [chats, checks] = await Promise.all([api.conversations(signal), api.symptomSessions(signal)]); const detailed = await Promise.all(checks.items.map(item => api.symptomSession(item.id, signal).catch(reason => { if (signal?.aborted) throw reason; return item; }))); if (!signal?.aborted) { setConversations(chats.items); setSessions(detailed); } } catch (reason) { if (!signal?.aborted) setError(protectError(reason)); } finally { if (!signal?.aborted) setLoading(false); } }, []);
  useEffect(() => { const controller = new AbortController(); void load(controller.signal); return () => controller.abort(); }, [load]);
  async function remove(kind: "conversation" | "symptom", id: string) {
    if (!window.confirm("Delete this saved item? This cannot be undone.")) return;
    setError(""); try { if (kind === "conversation") { await api.deleteConversation(id); setConversations(items => items.filter(item => item.id !== id)); } else { await api.deleteSymptomSession(id); setSessions(items => items.filter(item => item.id !== id)); } }
    catch (reason) { setError(protectError(reason)); }
  }
  const total = conversations.length + sessions.length;
  return <PageFrame><div className="page-intro-row"><div><p className="eyebrow">YOUR NOTES, IN ONE PLACE</p><h1>Health history</h1><p className="welcome-copy">Return to a past conversation or symptom check whenever it’s useful.</p></div><Link className="button button-primary" href="/chat">＋ New conversation</Link></div><div className="history-summary"><span className="history-summary-icon">↗</span><span><strong>Your reflections stay yours.</strong><small>Your saved conversations and check-ins.</small></span><span className="history-count">{total} {total === 1 ? "entry" : "entries"}</span></div>{error && <ErrorMessage message={error} onRetry={() => void load()} />}<div className="history-card"><div className="history-tabs" role="tablist" aria-label="History type"><button className={`history-tab${tab === "conversations" ? " active" : ""}`} type="button" role="tab" aria-selected={tab === "conversations"} onClick={() => setTab("conversations")}>Conversations <span>{conversations.length}</span></button><button className={`history-tab${tab === "symptoms" ? " active" : ""}`} type="button" role="tab" aria-selected={tab === "symptoms"} onClick={() => setTab("symptoms")}>Symptom checks <span>{sessions.length}</span></button></div>{loading ? <LoadingState label="Loading saved items…" /> : <><HistoryList kind="conversation" entries={conversations} empty="No conversations yet. Start one whenever you’re ready." hidden={tab !== "conversations"} onDelete={id => void remove("conversation", id)} /><HistoryList kind="symptom" entries={sessions} empty="No symptom checks yet. Start one from the symptom checker." hidden={tab !== "symptoms"} onDelete={id => void remove("symptom", id)} /></>}</div><MedicalDisclaimer /></PageFrame>;
}
export function HistoryList({ kind, entries, empty, hidden, onDelete }: { kind: "conversation" | "symptom"; entries: Conversation[] | SymptomSession[]; empty: string; hidden: boolean; onDelete: (id: string) => void }) {
  return <section className="history-list" role="tabpanel" hidden={hidden} aria-label={kind === "conversation" ? "Conversations" : "Symptom checks"}><div className="history-list-heading"><span>{kind === "conversation" ? "CONVERSATION" : "SYMPTOM CHECK"}</span><span>LAST UPDATED</span><span>ACTIONS</span></div>{entries.length ? entries.map(entry => {
    const title = kind === "conversation" ? (entry as Conversation).title : (entry as SymptomSession).entries?.[0]?.symptomName || "Symptom check";
    const date = kind === "conversation" ? (entry as Conversation).updatedAt : (entry as SymptomSession).updatedAt;
    const href = kind === "conversation" ? `/chat?conversation=${entry.id}` : `/symptoms?session=${entry.id}`;
    return <article className="history-row" key={entry.id}><span className={`history-type-icon${kind === "symptom" ? " type-amber" : ""}`}>{kind === "conversation" ? "◌" : "＋"}</span><div className="history-row-main"><strong>{title}</strong><small>{kind === "conversation" ? "Saved conversation" : `${(entry as SymptomSession).entries?.length ?? 0} symptom entries`}</small></div><time>{formatDate(date)}</time><div className="history-actions"><Link href={href} className="view-link">View <span>→</span></Link><button type="button" className="delete-button" aria-label={`Delete ${title}`} onClick={() => onDelete(entry.id)}>Delete</button></div></article>;
  }) : <p className="empty-state">{empty}</p>}</section>;
}
