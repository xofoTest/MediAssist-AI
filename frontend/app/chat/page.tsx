import { Suspense } from "react";
import { ChatPage } from "@/components/mediassist";

export default function Chat() {
  return <Suspense fallback={<div className="loading-state">Loading conversation…</div>}><ChatPage /></Suspense>;
}
