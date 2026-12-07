import { Sparkles } from "lucide-react";
import { Badge } from "@/components/ui/badge";

export default function HomePage() {
  return (
    <>
      <header className="topbar">
        <a className="brand" href="#home" aria-label="MediAssist AI home">
          <span className="brand-mark" aria-hidden="true">
            <span />
            <span />
          </span>
          <span className="brand-name">
            MediAssist<span>AI</span>
          </span>
        </a>
        <div className="topbar-right">
          <Badge className="environment">
            <span className="status-dot" aria-hidden="true" />
            Project foundation
          </Badge>
        </div>
      </header>

      <main id="home">
        <section className="hero page-shell" aria-labelledby="welcome-title">
          <div className="hero-copy">
            <p className="eyebrow">
              <span className="eyebrow-line" aria-hidden="true" />
              A thoughtful start to better health information
            </p>
            <h1 id="welcome-title">
              A clearer path to
              <br />
              <em>health answers.</em>
            </h1>
            <p className="hero-description">
              MediAssist AI is being built to make health information easier to understand and navigate. This is an early welcome to the service; assistant features are not available yet.
            </p>
            <div className="hero-footnote">
              <Sparkles className="sparkle" size={13} aria-hidden="true" />
              <span>A thoughtful start to better health information</span>
              <span className="footnote-divider" aria-hidden="true">
                ·
              </span>
              <span>Assistant features are not available yet</span>
            </div>
          </div>
        </section>
      </main>

      <footer className="site-footer">
        <span>© MediAssist AI</span>
        <span>
          Health information, made clearer <span className="footer-separator">/</span> Not medical advice
        </span>
      </footer>
    </>
  );
}
