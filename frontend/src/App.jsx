import { Suspense, lazy, useEffect, useSyncExternalStore } from "react";
import { BusyLabel, Skeleton } from "./components/Loading.jsx";
import OfflinePanel from "./components/OfflinePanel.jsx";
import { useBackend } from "./hooks/useBackend.js";
import { useHashRoute } from "./hooks/useHashRoute.js";
import { useHealth } from "./hooks/useHealth.js";
import { useRequests } from "./hooks/useRequests.js";
import { getRole, subscribeRole } from "./lib/role.js";
import { getSession, signOut, subscribeSession } from "./lib/session.js";
import LoginPage from "./pages/LoginPage.jsx";

const PAGES = [
  {
    id: "market",
    label: "Mercado",
    group: "flow",
    hue: 178,
    lede: "Transferências do período. O admin pesquisa na API e publica; o usuário consulta o que foi publicado. A revisão parte dessa lista.",
    load: () => import("./pages/MarketPage.jsx")
  },
  {
    id: "review",
    label: "Revisão",
    group: "flow",
    hue: 68,
    lede: "Filtre o resultado gravado no mercado, confira quem vai para o XML e por que o resto ficou de fora, e salve a lista. Cabem 5 revisões. Admin e usuário usam as mesmas.",
    load: () => import("./pages/ReviewPage.jsx")
  },
  {
    id: "xml",
    label: "Gerar XML",
    group: "flow",
    hue: 300,
    lede: "Escolha a revisão e a origem dos UIDs: o jogo aberto ou uma database já salva. Sem cópia salva, o jogo precisa estar aberto.",
    load: () => import("./pages/XmlPage.jsx")
  },
  {
    id: "database",
    label: "Mapear database",
    group: "tools",
    hue: 238,
    lede: "A primeira leitura com o jogo aberto grava jogadores, clubes e UIDs. Depois o mapeamento usa a cópia, com o jogo fechado.",
    load: () => import("./pages/DatabasePage.jsx")
  },
  {
    id: "browse",
    label: "Ver database",
    group: "tools",
    hue: 200,
    lede: "Consulta uma database salva: jogadores e times, com o UID curto e o UID longo do editor. O jogo pode ficar fechado.",
    load: () => import("./pages/BrowsePage.jsx")
  },
  {
    id: "editor",
    label: "Editor ao vivo",
    group: "tools",
    hue: 24,
    wide: true,
    lede: "Com um save aberto, pesquisa um clube e abre o plantel — principal, feminino, base ou time C. A ficha do clube grava saldo, orçamentos e instalações; a do jogador grava a pessoa. Depois é só salvar o jogo.",
    load: () => import("./pages/EditorPage.jsx")
  },
  {
    id: "integrations",
    label: "Integrações",
    group: "tools",
    hue: 142,
    lede: "Várias fontes podem ficar ligadas ao mesmo tempo. Verde responde, amarelo espera chave, vermelho está configurado mas falhou. O limite mostrado é sempre o do plano gratuito.",
    load: () => import("./pages/IntegrationsPage.jsx")
  }
];

const PAGE_IDS = PAGES.map((page) => page.id);
const VIEWS = Object.fromEntries(PAGES.map((page) => [page.id, lazy(page.load)]));
const FLOW = PAGES.filter((page) => page.group === "flow");
const TOOLS = PAGES.filter((page) => page.group === "tools");

export default function App() {
  const session = useSyncExternalStore(subscribeSession, getSession);
  return session ? <Shell session={session} /> : <LoginPage />;
}

function Shell({ session }) {
  const role = useSyncExternalStore(subscribeRole, getRole);
  const route = useHashRoute(PAGE_IDS, "market");
  const blocked = role === "user" && route === "integrations";
  const shown = blocked ? "market" : route;
  const tools = role === "admin" ? TOOLS : TOOLS.filter((item) => item.id !== "integrations");

  useEffect(() => {
    if (blocked) window.location.hash = "market";
  }, [blocked]);
  const backend = useBackend();
  const offline = backend.status === "offline";
  const health = useHealth(`${route}:${backend.status}`);
  const requests = useRequests();
  const current = offline ? undefined : requests.at(-1);
  const page = PAGES.find((p) => p.id === shown);
  const View = VIEWS[shown];
  const step = FLOW.indexOf(page) + 1;
  const badges = { review: health?.matchesReview, xml: health?.matchesConfirmed };

  return (
    <div className="app" style={{ "--hue": page.hue }}>
      <div className={current ? "progress is-active" : "progress"} aria-hidden="true" />
      <aside className="sidebar">
        <div className="brand">
          <p className="eyebrow">Pre-game editor · DB 2620</p>
          <p className="brand-name">FM26 <span>Market Updater</span></p>
        </div>
        <nav className="nav" aria-label="Seções">
          <NavGroup title="Fluxo" pages={FLOW} route={shown} badges={badges} rail />
          <NavGroup title="Ferramentas" pages={tools} route={shown} badges={badges} />
        </nav>
        <div className="sidebar-foot">
          <div className="session">
            <p>
              <span className="session-name">{session.name}</span>
              <span className="session-role">{role === "admin" ? "Admin" : "Usuário"}</span>
            </p>
            <button type="button" className="btn btn-ghost session-out" onClick={signOut}>Sair</button>
          </div>
          <p className={`connection connection-${backend.status}`}>
            <span className="connection-dot" aria-hidden="true" />
            {offline ? "API fora do ar" : backend.status === "online" ? "API conectada" : "Conectando à API…"}
          </p>
          {health && !offline ? (
            <dl>
              <div><dt>Jogadores FM</dt><dd>{health.fmPlayers}</dd></div>
              <div><dt>Clubes</dt><dd>{health.clubs}</dd></div>
              <div><dt>Nações</dt><dd>{health.nations}</dd></div>
            </dl>
          ) : null}
        </div>
      </aside>

      <main className={page.wide ? "main is-wide" : "main"}>
        <header className="page-head">
          <div className="page-head-top">
            <p className="eyebrow">{step ? `Passo ${step} de ${FLOW.length}` : "Ferramenta"}</p>
            {current ? (
              <span className="activity" key={current.id}>
                <BusyLabel label={requests.length > 1 ? `${current.label} (+${requests.length - 1})` : current.label} startedAt={current.startedAt} />
              </span>
            ) : null}
          </div>
          <h1>{page.label}</h1>
          <p className="lede">{page.lede}</p>
        </header>
        {offline ? (
          <OfflinePanel checking={backend.checking} onRetry={backend.retry} />
        ) : (
          <Suspense fallback={<Skeleton count={4} label="Abrindo a página" />}>
            <View />
          </Suspense>
        )}
      </main>
    </div>
  );
}

function NavGroup({ title, pages, route, badges, rail = false }) {
  return (
    <div className="nav-group">
      <p className="nav-title">{title}</p>
      <ol className={rail ? "nav-list nav-rail" : "nav-list"}>
        {pages.map((page) => {
          const badge = badges[page.id];
          return (
            <li key={page.id}>
              <a
                href={`#${page.id}`}
                className="nav-link"
                style={{ "--item-hue": page.hue }}
                aria-current={route === page.id ? "page" : undefined}
                onPointerEnter={page.load}
                onFocus={page.load}
              >
                <span className="nav-dot" aria-hidden="true" />
                <span className="nav-label">{page.label}</span>
                {badge ? <span className="nav-badge" title="Movimentos nesta etapa">{badge}</span> : null}
              </a>
            </li>
          );
        })}
      </ol>
    </div>
  );
}
