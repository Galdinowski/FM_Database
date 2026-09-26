import { Suspense, lazy } from "react";
import { BusyLabel, Skeleton } from "./components/Loading.jsx";
import OfflinePanel from "./components/OfflinePanel.jsx";
import { useBackend } from "./hooks/useBackend.js";
import { useHashRoute } from "./hooks/useHashRoute.js";
import { useHealth } from "./hooks/useHealth.js";
import { useRequests } from "./hooks/useRequests.js";

const PAGES = [
  {
    id: "market",
    label: "Mercado",
    group: "flow",
    hue: 178,
    lede: "Três janelas de 2026: Europa (Big 5 + Portugal), mundo árabe (Arábia Saudita, Catar, EAU) e América do Sul (AFA + CBF). Clique numa janela para buscar esse intervalo na Bzzoiro. Time, liga e jogador filtram o que já está salvo.",
    load: () => import("./pages/MarketPage.jsx")
  },
  {
    id: "review",
    label: "Revisão",
    group: "flow",
    hue: 68,
    lede: "Sincroniza o mercado atual, um clube ou um jogador e pontua os candidatos do FM. Filtre os incompletos e, se um time não foi encontrado, escreva o nome dele como está na database. Nada entra no XML sem ser confirmado.",
    load: () => import("./pages/ReviewPage.jsx")
  },
  {
    id: "xml",
    label: "Gerar XML",
    group: "flow",
    hue: 300,
    lede: "Só movimentos confirmados entram no changeset. Importe o XML no Pre-Game Editor, salve o FMF e comece um save novo.",
    load: () => import("./pages/XmlPage.jsx")
  },
  {
    id: "database",
    label: "Mapear database",
    group: "tools",
    hue: 238,
    lede: "Com o Football Manager aberto e a database carregada, esta tela lê os jogadores na memória do fm.exe, busca as transferências recentes da fonte e gera o XML do Pre-Game Editor.",
    load: () => import("./pages/DatabasePage.jsx")
  },
  {
    id: "editor",
    label: "Editor ao vivo",
    group: "tools",
    hue: 24,
    lede: "Com um save aberto, pesquisa um clube e abre o plantel — principal, feminino, base ou time C — para editar o jogador direto na memória do fm.exe. Depois é só salvar o jogo.",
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
  const route = useHashRoute(PAGE_IDS, "market");
  const backend = useBackend();
  const offline = backend.status === "offline";
  const health = useHealth(`${route}:${backend.status}`);
  const requests = useRequests();
  const current = offline ? undefined : requests.at(-1);
  const page = PAGES.find((p) => p.id === route);
  const View = VIEWS[route];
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
          <NavGroup title="Fluxo" pages={FLOW} route={route} badges={badges} rail />
          <NavGroup title="Ferramentas" pages={TOOLS} route={route} badges={badges} />
        </nav>
        <div className="sidebar-foot">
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

      <main className="main">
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
