import { Suspense } from "react";
import { SymptomsPage } from "@/components/mediassist";

export default function Symptoms() {
  return <Suspense fallback={<div className="loading-state">Loading symptom checker…</div>}><SymptomsPage /></Suspense>;
}
