import { useEffect, useId, useState } from "react";
import { api } from "../lib/api.js";

export default function ClubField({ label, apiName, clubName, missing, disabled, onPick, onError }) {
  const listId = useId();
  const [query, setQuery] = useState(clubName ?? "");
  const [options, setOptions] = useState([]);
  const [open, setOpen] = useState(false);
  const [active, setActive] = useState(0);
  const [searching, setSearching] = useState(false);
  const typed = query.trim();
  const unchanged = typed === (clubName ?? "").trim();

  useEffect(() => {
    setQuery(clubName ?? "");
    setOpen(false);
    setOptions([]);
  }, [clubName]);

  useEffect(() => {
    if (!open || typed.length < 2 || unchanged) {
      setOptions([]);
      setSearching(false);
      return;
    }

    const controller = new AbortController();
    const timer = setTimeout(() => {
      setSearching(true);
      api(`/clubs?q=${encodeURIComponent(typed)}`, { silent: true, signal: controller.signal })
        .then((data) => {
          setOptions(Array.isArray(data) ? data.slice(0, 12) : []);
          setActive(0);
        })
        .catch((ex) => {
          if (ex.name === "AbortError") return;
          setOptions([]);
          onError(ex.message);
        })
        .finally(() => {
          if (!controller.signal.aborted) setSearching(false);
        });
    }, 180);

    return () => {
      clearTimeout(timer);
      controller.abort();
    };
  }, [typed, open, unchanged, onError]);

  function choose(club) {
    const previous = query;
    setOpen(false);
    setOptions([]);
    setQuery(club.name);
    Promise.resolve(onPick(club)).catch(() => setQuery(previous));
  }

  function onKeyDown(event) {
    if (event.key === "ArrowDown" && options.length) {
      event.preventDefault();
      setActive((index) => (index + 1) % options.length);
    } else if (event.key === "ArrowUp" && options.length) {
      event.preventDefault();
      setActive((index) => (index - 1 + options.length) % options.length);
    } else if (event.key === "Enter" && open && options[active]) {
      event.preventDefault();
      choose(options[active]);
    } else if (event.key === "Escape") {
      setOpen(false);
    }
  }

  const showEmpty = open && !searching && typed.length >= 2 && !unchanged && options.length === 0;

  return (
    <label className={missing ? "field club-field is-missing" : "field club-field"}>
      <span>{label}</span>
      <input
        value={query}
        disabled={disabled}
        role="combobox"
        aria-expanded={open && (options.length > 0 || showEmpty)}
        aria-controls={listId}
        aria-autocomplete="list"
        placeholder={apiName ? `Database · API: ${apiName}` : "Nome na database"}
        onChange={(event) => {
          setQuery(event.target.value);
          setOpen(true);
        }}
        onFocus={() => setOpen(true)}
        onKeyDown={onKeyDown}
      />
      {searching ? <p className="hint">Procurando na database…</p> : null}
      {options.length ? (
        <ul className="club-list" id={listId} role="listbox">
          {options.map((club, index) => (
            <li key={club.shortId}>
              <button
                type="button"
                role="option"
                aria-selected={index === active}
                onMouseDown={(event) => event.preventDefault()}
                onClick={() => choose(club)}
              >
                {club.name}
              </button>
            </li>
          ))}
        </ul>
      ) : null}
      {showEmpty ? <p className="hint">Nenhum clube com esse nome na database.</p> : null}
    </label>
  );
}
