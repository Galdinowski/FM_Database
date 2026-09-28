import { useEffect, useState, useSyncExternalStore } from "react";
import { getRole, setRole, subscribeRole } from "../lib/role.js";
import { signIn } from "../lib/session.js";

const FORMATION = [
  { abbr: "GOL", label: "Goleiro", x: 6, y: 50 },
  { abbr: "LE", label: "Lateral esquerdo", x: 24, y: 14 },
  { abbr: "ZAG", label: "Zagueiro", x: 20, y: 37 },
  { abbr: "ZAG", label: "Zagueiro", x: 20, y: 63 },
  { abbr: "LD", label: "Lateral direito", x: 24, y: 86 },
  { abbr: "VOL", label: "Volante", x: 37, y: 50 },
  { abbr: "MC", label: "Meia central", x: 50, y: 29 },
  { abbr: "MC", label: "Meia central", x: 50, y: 71 },
  { abbr: "PE", label: "Ponta esquerda", x: 71, y: 17 },
  { abbr: "ATA", label: "Atacante", x: 80, y: 50 },
  { abbr: "PD", label: "Ponta direita", x: 71, y: 83 }
];

export default function LoginPage() {
  const role = useSyncExternalStore(subscribeRole, getRole);
  const [name, setName] = useState("");
  const [password, setPassword] = useState("");
  const [reveal, setReveal] = useState(false);

  function enter(event) {
    event.preventDefault();
    if (!window.location.hash) window.location.hash = "market";
    signIn(name);
  }

  return (
    <div className="login">
      <section className="login-board" aria-hidden="true">
        <div className="pitch">
          <PitchLines />
          {FORMATION.map((spot, index) => (
            <span
              key={`${spot.abbr}-${index}`}
              className="magnet"
              title={spot.label}
              style={{ "--x": `${spot.x}%`, "--y": `${spot.y}%`, "--i": index }}
            >
              {spot.abbr}
            </span>
          ))}
          <PitchBall />
        </div>
      </section>

      <header className="login-copy">
        <p className="eyebrow">FM26 · Market Updater</p>
        <h1>
          O mercado mudou.
          <span>Sua database acompanha.</span>
        </h1>
        <p className="login-lede">
          Puxe as transferências da temporada, revise cada movimento e grave direto no seu save do Football Manager.
        </p>
      </header>

      <form className="pass" onSubmit={enter}>
        <div className="pass-top">
          <span className="pass-slot" aria-hidden="true" />
          <p className="kicker">Credencial de acesso</p>
          <p className="pass-title">Sala da diretoria</p>
        </div>

        <div className="pass-body">
          <label className="field">
            <span>Usuário</span>
            <input
              value={name}
              autoComplete="username"
              placeholder="Seu nome de treinador"
              autoFocus
              onChange={(event) => setName(event.target.value)}
            />
          </label>

          <div className="field">
            <label htmlFor="login-password">Senha</label>
            <div className="pass-secret">
              <input
                id="login-password"
                type={reveal ? "text" : "password"}
                value={password}
                autoComplete="current-password"
                placeholder="••••••••"
                onChange={(event) => setPassword(event.target.value)}
              />
              <button type="button" className="pass-reveal" onClick={() => setReveal((value) => !value)} aria-pressed={reveal}>
                {reveal ? "Ocultar" : "Mostrar"}
              </button>
            </div>
          </div>

          <div className="field">
            <span>Entrar como</span>
            <div className="mode-switch" role="tablist" aria-label="Perfil">
              <button type="button" role="tab" aria-selected={role === "admin"} onClick={() => setRole("admin")}>Admin</button>
              <button type="button" role="tab" aria-selected={role === "user"} onClick={() => setRole("user")}>Usuário</button>
            </div>
          </div>

          <button type="submit" className="btn btn-primary pass-submit">Entrar</button>
        </div>

        <p className="pass-foot">Nesta versão o acesso é livre: qualquer usuário e senha entram.</p>
      </form>
    </div>
  );
}

const KICKOFF_MS = FORMATION.length * 70 + 1250;
const HOLD_MS = 700;

function passDuration(from, to) {
  const distance = Math.hypot(to.x - from.x, (to.y - from.y) * 0.65);
  return Math.round(900 + distance * 20);
}

function PitchBall() {
  const [pass, setPass] = useState({ at: 0, duration: 0, count: 0 });

  useEffect(() => {
    if (window.matchMedia("(prefers-reduced-motion: reduce)").matches) return undefined;

    let at = 0;
    let count = 0;
    let timer = setTimeout(function kick() {
      let next = Math.floor(Math.random() * (FORMATION.length - 1));
      if (next >= at) next += 1;
      const duration = passDuration(FORMATION[at], FORMATION[next]);
      at = next;
      count += 1;
      setPass({ at, duration, count });
      timer = setTimeout(kick, duration + HOLD_MS);
    }, KICKOFF_MS);

    return () => clearTimeout(timer);
  }, []);

  const spot = FORMATION[pass.at];
  return (
    <span
      className="ball"
      style={{ "--x": `${spot.x}%`, "--y": `${spot.y}%`, "--pass": `${pass.duration}ms` }}
    >
      <span className="ball-spot">
        <span key={pass.count} className="ball-body" />
      </span>
    </span>
  );
}

function PitchLines() {
  return (
    <svg className="pitch-lines" viewBox="0 0 105 68" preserveAspectRatio="none">
      <rect x="0.5" y="0.5" width="104" height="67" />
      <line x1="52.5" y1="0.5" x2="52.5" y2="67.5" />
      <circle cx="52.5" cy="34" r="9.15" />
      <circle cx="52.5" cy="34" r="0.5" className="dot" />
      <rect x="0.5" y="13.84" width="16.5" height="40.32" />
      <rect x="0.5" y="24.84" width="5.5" height="18.32" />
      <circle cx="11" cy="34" r="0.5" className="dot" />
      <path d="M 17 26.7 A 9.15 9.15 0 0 1 17 41.3" />
      <rect x="88" y="13.84" width="16.5" height="40.32" />
      <rect x="99" y="24.84" width="5.5" height="18.32" />
      <circle cx="94" cy="34" r="0.5" className="dot" />
      <path d="M 88 26.7 A 9.15 9.15 0 0 0 88 41.3" />
    </svg>
  );
}
