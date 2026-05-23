import { useState, useEffect, useCallback, useRef } from "react";

const CATEGORIES = [
  { key: "alljobs",         label: "All Jobs",         icon: "ti-briefcase",     color: "blue",   source: "JSearch",   cron: "0 1 * * *" },
  { key: "startupjobs",     label: "Startup Jobs",     icon: "ti-rocket",        color: "purple", source: "TheMuse",   cron: "0 2 * * *" },
  { key: "universityjobs",  label: "University Jobs",  icon: "ti-school",        color: "green",  source: "USAJobs",   cron: "0 3 * * *" },
  { key: "nonprofitjobs",   label: "Non-Profit Jobs",  icon: "ti-heart",         color: "pink",   source: "TheMuse",   cron: "0 4 * * *" },
  { key: "contractjobs",    label: "Contract Jobs",    icon: "ti-file-text",     color: "amber",  source: "JSearch",   cron: "0 0 * * *" },
  { key: "h1bjobs",         label: "H1B Jobs",         icon: "ti-world",         color: "teal",   source: "JSearch",   cron: "0 5 * * *" },
  { key: "primevendorjobs", label: "Prime Vendor Jobs",icon: "ti-building",      color: "coral",  source: "JSearch",   cron: "0 6 * * *" },
];

const COLOR_MAP = {
  blue:   { bg: "#E6F1FB", text: "#0C447C", border: "#185FA5" },
  purple: { bg: "#EEEDFE", text: "#3C3489", border: "#534AB7" },
  green:  { bg: "#EAF3DE", text: "#27500A", border: "#3B6D11" },
  pink:   { bg: "#FBEAF0", text: "#72243E", border: "#993556" },
  amber:  { bg: "#FAEEDA", text: "#633806", border: "#854F0B" },
  teal:   { bg: "#E1F5EE", text: "#085041", border: "#0F6E56" },
  coral:  { bg: "#FAECE7", text: "#712B13", border: "#993C1D" },
};

const STATUS_STYLE = {
  Running:   { bg: "#E6F1FB", text: "#185FA5", dot: "#378ADD" },
  Completed: { bg: "#EAF3DE", text: "#27500A", dot: "#639922" },
  Failed:    { bg: "#FCEBEB", text: "#791F1F", dot: "#E24B4A" },
  Cancelled: { bg: "#F1EFE8", text: "#444441", dot: "#888780" },
  Pending:   { bg: "#FAEEDA", text: "#633806", dot: "#EF9F27" },
};

function cronToHuman(cron) {
  const map = {
    "0 0 * * *": "Daily at midnight UTC",
    "0 1 * * *": "Daily at 1:00 AM UTC",
    "0 2 * * *": "Daily at 2:00 AM UTC",
    "0 3 * * *": "Daily at 3:00 AM UTC",
    "0 4 * * *": "Daily at 4:00 AM UTC",
    "0 5 * * *": "Daily at 5:00 AM UTC",
    "0 6 * * *": "Daily at 6:00 AM UTC",
    "0 */6 * * *": "Every 6 hours",
    "0 0,12 * * *": "Twice daily (midnight & noon)",
  };
  return map[cron] || cron;
}

function timeAgo(dateStr) {
  if (!dateStr) return null;
  const diff = Date.now() - new Date(dateStr).getTime();
  const m = Math.floor(diff / 60000);
  if (m < 1) return "just now";
  if (m < 60) return `${m}m ago`;
  const h = Math.floor(m / 60);
  if (h < 24) return `${h}h ago`;
  return `${Math.floor(h / 24)}d ago`;
}

function fmt(n) { return (n ?? 0).toLocaleString(); }
function dur(s) {
  if (!s) return "—";
  if (s < 60) return `${s}s`;
  return `${Math.floor(s / 60)}m ${s % 60}s`;
}

export default function JobDashboard() {
  const [apiUrl, setApiUrl]     = useState("http://localhost:5280");
  const [token, setToken]       = useState("");
  const [connected, setConnected] = useState(false);
  const [connecting, setConnecting] = useState(false);
  const [connError, setConnError] = useState("");

  const [latestRuns, setLatestRuns]   = useState({});
  const [allRuns, setAllRuns]         = useState([]);
  const [totalRuns, setTotalRuns]     = useState(0);
  const [runPage, setRunPage]         = useState(1);
  const [filterCat, setFilterCat]     = useState("");
  const [filterStatus, setFilterStatus] = useState("");

  const [modal, setModal]         = useState(null);
  const [triggerInput, setTriggerInput] = useState({ hoursBack: 25, maxPages: 50, parallelPages: 3, searchQuery: "", location: "United States" });
  const [triggering, setTriggering]   = useState({});
  const [cancelling, setCancelling]   = useState({});
  const [lastTriggered, setLastTriggered] = useState({});

  const [activeTab, setActiveTab] = useState("dashboard");
  const pollRef = useRef(null);

  const headers = useCallback(() => ({
    "Content-Type": "application/json",
    Authorization: `Bearer ${token}`,
  }), [token]);

  const apiFetch = useCallback(async (path, opts = {}) => {
    const res = await fetch(`${apiUrl}${path}`, { ...opts, headers: { ...headers(), ...(opts.headers || {}) } });
    if (!res.ok) throw new Error(`${res.status} ${res.statusText}`);
    return res.json();
  }, [apiUrl, headers]);

  const connect = async () => {
    setConnecting(true); setConnError("");
    try {
      await apiFetch("/health");
      setConnected(true);
    } catch {
      try {
        await apiFetch("/api/fetchjobs/categories");
        setConnected(true);
      } catch (e) { setConnError("Cannot reach API. Check URL and token."); }
    }
    setConnecting(false);
  };

  const loadRuns = useCallback(async () => {
    if (!connected) return;
    try {
      const cat  = filterCat    ? `/runs/${filterCat}` : "/runs";
      const qs   = filterStatus ? `?status=${filterStatus}&pageNumber=${runPage}&pageSize=15` : `?pageNumber=${runPage}&pageSize=15`;
      const data = await apiFetch(`/api/fetchjobs${cat}${qs}`);
      setAllRuns(Array.isArray(data.Entity) ? data.Entity : []);
      setTotalRuns(data.TotalRecords ?? 0);
    } catch {}
  }, [connected, apiFetch, filterCat, filterStatus, runPage]);

  const loadLatestRuns = useCallback(async () => {
    if (!connected) return;
    try {
      const data = await apiFetch("/api/fetchjobs/runs?pageSize=50");
      const runs = Array.isArray(data.Entity) ? data.Entity : [];
      const latest = {};
      runs.forEach(r => {
        if (!latest[r.JobCategory] || new Date(r.StartedAt) > new Date(latest[r.JobCategory].StartedAt))
          latest[r.JobCategory] = r;
      });
      setLatestRuns(latest);
    } catch {}
  }, [connected, apiFetch]);

  useEffect(() => {
    if (!connected) return;
    loadLatestRuns();
    loadRuns();
    pollRef.current = setInterval(() => { loadLatestRuns(); loadRuns(); }, 5000);
    return () => clearInterval(pollRef.current);
  }, [connected, loadLatestRuns, loadRuns]);

  useEffect(() => { loadRuns(); }, [filterCat, filterStatus, runPage, loadRuns]);

  const triggerFetch = async (categoryKey) => {
    setTriggering(p => ({ ...p, [categoryKey]: true }));
    try {
      const res = await apiFetch(`/api/fetchjobs/${categoryKey}/run`, {
        method: "POST",
        body: JSON.stringify(triggerInput),
      });
      setLastTriggered(p => ({ ...p, [categoryKey]: new Date().toISOString() }));
      setModal(null);
      setTimeout(() => { loadLatestRuns(); loadRuns(); }, 1000);
    } catch (e) {
      alert(`Trigger failed: ${e.message}`);
    }
    setTriggering(p => ({ ...p, [categoryKey]: false }));
  };

  const cancelJob = async (taskId) => {
    setCancelling(p => ({ ...p, [taskId]: true }));
    try {
      await apiFetch(`/api/fetchjobs/cancel/${taskId}`, { method: "POST" });
      setTimeout(() => { loadLatestRuns(); loadRuns(); }, 1000);
    } catch (e) { alert(`Cancel failed: ${e.message}`); }
    setCancelling(p => ({ ...p, [taskId]: false }));
  };

  const runningCount = Object.values(latestRuns).filter(r => r?.Status === "Running").length;

  if (!connected) {
    return (
      <div style={{ padding: "2rem 0" }}>
        <h2 className="sr-only">CareerPanda Job Dashboard — connect to your API to manage background jobs</h2>
        <div style={{ maxWidth: 480, margin: "0 auto" }}>
          <div style={{ display: "flex", alignItems: "center", gap: 10, marginBottom: "1.5rem" }}>
            <i className="ti ti-layout-dashboard" style={{ fontSize: 24, color: "var(--color-text-secondary)" }} aria-hidden="true" />
            <div>
              <p style={{ margin: 0, fontWeight: 500, fontSize: 16 }}>CareerPanda Job Dashboard</p>
              <p style={{ margin: 0, fontSize: 13, color: "var(--color-text-secondary)" }}>Connect to your API to manage background jobs</p>
            </div>
          </div>

          <div style={{ background: "var(--color-background-primary)", border: "0.5px solid var(--color-border-tertiary)", borderRadius: "var(--border-radius-lg)", padding: "1.25rem" }}>
            <div style={{ marginBottom: 12 }}>
              <label style={{ fontSize: 12, color: "var(--color-text-secondary)", display: "block", marginBottom: 4 }}>API Base URL</label>
              <input value={apiUrl} onChange={e => setApiUrl(e.target.value)} placeholder="http://localhost:5280" style={{ width: "100%", boxSizing: "border-box" }} />
            </div>
            <div style={{ marginBottom: 16 }}>
              <label style={{ fontSize: 12, color: "var(--color-text-secondary)", display: "block", marginBottom: 4 }}>Bearer Token (from POST /api/login)</label>
              <input type="password" value={token} onChange={e => setToken(e.target.value)} placeholder="eyJhbGci..." style={{ width: "100%", boxSizing: "border-box" }} />
            </div>
            {connError && <p style={{ fontSize: 12, color: "var(--color-text-danger)", marginBottom: 12 }}>{connError}</p>}
            <button onClick={connect} disabled={connecting} style={{ width: "100%" }}>
              {connecting ? "Connecting…" : "Connect →"}
            </button>
            <p style={{ fontSize: 11, color: "var(--color-text-tertiary)", marginTop: 10, marginBottom: 0, textAlign: "center" }}>
              Get your token from Swagger: POST /api/login → copy the token value
            </p>
          </div>
        </div>
      </div>
    );
  }

  return (
    <div style={{ padding: "1rem 0" }}>
      <h2 className="sr-only">CareerPanda Job Dashboard — manage and monitor background job fetches</h2>

      {/* ── Header ── */}
      <div style={{ display: "flex", alignItems: "center", justifyContent: "space-between", marginBottom: "1rem" }}>
        <div style={{ display: "flex", alignItems: "center", gap: 10 }}>
          <i className="ti ti-layout-dashboard" style={{ fontSize: 20, color: "var(--color-text-secondary)" }} aria-hidden="true" />
          <span style={{ fontWeight: 500, fontSize: 15 }}>Job Dashboard</span>
          {runningCount > 0 && (
            <span style={{ background: "#E6F1FB", color: "#185FA5", fontSize: 11, padding: "2px 8px", borderRadius: 20, fontWeight: 500 }}>
              {runningCount} running
            </span>
          )}
        </div>
        <div style={{ display: "flex", gap: 8, alignItems: "center" }}>
          <span style={{ fontSize: 11, color: "var(--color-text-secondary)" }}>{apiUrl}</span>
          <button onClick={() => { setConnected(false); setAllRuns([]); setLatestRuns({}); }} style={{ fontSize: 11, padding: "4px 10px" }}>
            <i className="ti ti-logout" aria-hidden="true" style={{ marginRight: 4 }} />Disconnect
          </button>
        </div>
      </div>

      {/* ── Tabs ── */}
      <div style={{ display: "flex", gap: 4, marginBottom: "1rem", borderBottom: "0.5px solid var(--color-border-tertiary)", paddingBottom: "0.5rem" }}>
        {[["dashboard", "ti-layout-grid", "Dashboard"], ["history", "ti-history", "Run History"]].map(([t, ic, lbl]) => (
          <button key={t} onClick={() => setActiveTab(t)} style={{
            padding: "5px 14px", fontSize: 13, fontWeight: activeTab === t ? 500 : 400,
            background: activeTab === t ? "var(--color-background-secondary)" : "transparent",
            border: "0.5px solid " + (activeTab === t ? "var(--color-border-secondary)" : "transparent"),
            borderRadius: "var(--border-radius-md)", display: "flex", alignItems: "center", gap: 6
          }}>
            <i className={`ti ${ic}`} style={{ fontSize: 14 }} aria-hidden="true" />{lbl}
          </button>
        ))}
      </div>

      {/* ── Dashboard Tab ── */}
      {activeTab === "dashboard" && (
        <>
          {/* Summary Stats */}
          <div style={{ display: "grid", gridTemplateColumns: "repeat(4, minmax(0,1fr))", gap: 10, marginBottom: "1rem" }}>
            {[
              ["Total Runs", Object.values(latestRuns).length > 0 ? totalRuns : "—", "ti-refresh"],
              ["Running Now", runningCount, "ti-player-play"],
              ["Jobs Inserted Today", Object.values(latestRuns).reduce((a, r) => a + (r?.TotalInserted || 0), 0), "ti-database"],
              ["Active Categories", Object.values(latestRuns).filter(r => r?.Status === "Completed").length, "ti-check"],
            ].map(([lbl, val, ic]) => (
              <div key={lbl} style={{ background: "var(--color-background-secondary)", borderRadius: "var(--border-radius-md)", padding: "0.75rem 1rem" }}>
                <div style={{ display: "flex", alignItems: "center", gap: 6, marginBottom: 4 }}>
                  <i className={`ti ${ic}`} style={{ fontSize: 14, color: "var(--color-text-secondary)" }} aria-hidden="true" />
                  <span style={{ fontSize: 11, color: "var(--color-text-secondary)" }}>{lbl}</span>
                </div>
                <p style={{ margin: 0, fontSize: 22, fontWeight: 500 }}>{fmt(val)}</p>
              </div>
            ))}
          </div>

          {/* Category Cards */}
          <div style={{ display: "grid", gridTemplateColumns: "repeat(auto-fit, minmax(280px, 1fr))", gap: 10 }}>
            {CATEGORIES.map(cat => {
              const run   = latestRuns[cat.label] || latestRuns[cat.key] ||
                Object.values(latestRuns).find(r => r?.JobCategory?.toLowerCase() === cat.key) || null;
              const c     = COLOR_MAP[cat.color];
              const s     = run ? (STATUS_STYLE[run.Status] || STATUS_STYLE.Pending) : null;
              const isBusy = triggering[cat.key];

              return (
                <div key={cat.key} style={{ background: "var(--color-background-primary)", border: "0.5px solid var(--color-border-tertiary)", borderRadius: "var(--border-radius-lg)", padding: "1rem 1.25rem" }}>

                  {/* Card Header */}
                  <div style={{ display: "flex", alignItems: "flex-start", justifyContent: "space-between", marginBottom: 10 }}>
                    <div style={{ display: "flex", alignItems: "center", gap: 10 }}>
                      <div style={{ width: 36, height: 36, borderRadius: "var(--border-radius-md)", background: c.bg, display: "flex", alignItems: "center", justifyContent: "center", flexShrink: 0 }}>
                        <i className={`ti ${cat.icon}`} style={{ fontSize: 18, color: c.text }} aria-hidden="true" />
                      </div>
                      <div>
                        <p style={{ margin: 0, fontWeight: 500, fontSize: 13 }}>{cat.label}</p>
                        <p style={{ margin: 0, fontSize: 11, color: "var(--color-text-secondary)" }}>{cat.source}</p>
                      </div>
                    </div>

                    {run && s && (
                      <div style={{ display: "flex", alignItems: "center", gap: 5, background: s.bg, borderRadius: 20, padding: "3px 8px" }}>
                        <div style={{
                          width: 6, height: 6, borderRadius: "50%", background: s.dot, flexShrink: 0,
                          ...(run.Status === "Running" ? { animation: "pulse 1.5s infinite" } : {})
                        }} />
                        <span style={{ fontSize: 11, color: s.text, fontWeight: 500 }}>{run.Status}</span>
                      </div>
                    )}
                  </div>

                  {/* Progress bar for running */}
                  {run?.Status === "Running" && (
                    <div style={{ height: 3, background: "var(--color-background-secondary)", borderRadius: 2, marginBottom: 10, overflow: "hidden" }}>
                      <div style={{ height: "100%", width: `${Math.min((run.PagesFetched / (run.MaxPages || 50)) * 100, 95)}%`, background: c.border, borderRadius: 2, transition: "width 1s ease" }} />
                    </div>
                  )}

                  {/* Stats */}
                  {run ? (
                    <div style={{ display: "grid", gridTemplateColumns: "repeat(3, 1fr)", gap: 6, marginBottom: 10 }}>
                      {[["Inserted", run.TotalInserted], ["Updated", run.TotalUpdated], ["Errors", run.TotalErrors]].map(([l, v]) => (
                        <div key={l} style={{ background: "var(--color-background-secondary)", borderRadius: "var(--border-radius-md)", padding: "6px 8px", textAlign: "center" }}>
                          <p style={{ margin: 0, fontSize: 15, fontWeight: 500 }}>{fmt(v)}</p>
                          <p style={{ margin: 0, fontSize: 10, color: "var(--color-text-secondary)" }}>{l}</p>
                        </div>
                      ))}
                    </div>
                  ) : (
                    <div style={{ background: "var(--color-background-secondary)", borderRadius: "var(--border-radius-md)", padding: "8px 12px", marginBottom: 10 }}>
                      <p style={{ margin: 0, fontSize: 12, color: "var(--color-text-secondary)" }}>No runs yet</p>
                    </div>
                  )}

                  {/* Cron + last run */}
                  <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 10 }}>
                    <div style={{ display: "flex", alignItems: "center", gap: 4 }}>
                      <i className="ti ti-clock" style={{ fontSize: 12, color: "var(--color-text-tertiary)" }} aria-hidden="true" />
                      <span style={{ fontSize: 11, color: "var(--color-text-secondary)" }}>{cronToHuman(cat.cron)}</span>
                    </div>
                    {run && <span style={{ fontSize: 11, color: "var(--color-text-tertiary)" }}>{timeAgo(run.StartedAt)}</span>}
                  </div>

                  {/* Actions */}
                  <div style={{ display: "flex", gap: 6 }}>
                    <button
                      onClick={() => { setModal(cat); setTriggerInput({ hoursBack: 25, maxPages: 50, parallelPages: 3, searchQuery: "", location: "United States" }); }}
                      disabled={isBusy}
                      style={{ flex: 1, display: "flex", alignItems: "center", justifyContent: "center", gap: 6, fontSize: 12, padding: "6px 0", background: c.bg, color: c.text, border: `0.5px solid ${c.border}`, borderRadius: "var(--border-radius-md)" }}
                    >
                      <i className="ti ti-player-play" style={{ fontSize: 13 }} aria-hidden="true" />
                      {isBusy ? "Triggering…" : "Run Now"}
                    </button>
                    {run?.Status === "Running" && (
                      <button onClick={() => cancelJob(run.Id)} disabled={cancelling[run.Id]}
                        style={{ padding: "6px 10px", fontSize: 12, background: "#FCEBEB", color: "#791F1F", border: "0.5px solid #E24B4A", borderRadius: "var(--border-radius-md)" }}>
                        <i className="ti ti-x" style={{ fontSize: 13 }} aria-hidden="true" />
                      </button>
                    )}
                  </div>
                </div>
              );
            })}
          </div>
        </>
      )}

      {/* ── Run History Tab ── */}
      {activeTab === "history" && (
        <div>
          {/* Filters */}
          <div style={{ display: "flex", gap: 10, marginBottom: "1rem", flexWrap: "wrap" }}>
            <select value={filterCat} onChange={e => { setFilterCat(e.target.value); setRunPage(1); }} style={{ fontSize: 13 }}>
              <option value="">All Categories</option>
              {CATEGORIES.map(c => <option key={c.key} value={c.key}>{c.label}</option>)}
            </select>
            <select value={filterStatus} onChange={e => { setFilterStatus(e.target.value); setRunPage(1); }} style={{ fontSize: 13 }}>
              <option value="">All Statuses</option>
              {["Running", "Completed", "Failed", "Cancelled"].map(s => <option key={s} value={s}>{s}</option>)}
            </select>
            <button onClick={() => { setFilterCat(""); setFilterStatus(""); setRunPage(1); }} style={{ fontSize: 12, padding: "4px 12px" }}>
              <i className="ti ti-refresh" style={{ fontSize: 13, marginRight: 4 }} aria-hidden="true" />Refresh
            </button>
            <span style={{ marginLeft: "auto", fontSize: 12, color: "var(--color-text-secondary)", alignSelf: "center" }}>
              {totalRuns} total runs · auto-refresh every 5s
            </span>
          </div>

          {/* Runs table */}
          {allRuns.length === 0 ? (
            <div style={{ textAlign: "center", padding: "3rem 0", color: "var(--color-text-secondary)", fontSize: 14 }}>
              <i className="ti ti-database-off" style={{ fontSize: 32, display: "block", marginBottom: 8 }} aria-hidden="true" />
              No fetch runs found
            </div>
          ) : (
            <div style={{ overflowX: "auto" }}>
              <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 12 }}>
                <thead>
                  <tr style={{ borderBottom: "0.5px solid var(--color-border-tertiary)" }}>
                    {["Category", "Status", "Started", "Duration", "Fetched", "Inserted", "Updated", "Errors", "Pages", "Actions"].map(h => (
                      <th key={h} style={{ textAlign: "left", padding: "6px 8px", fontWeight: 500, color: "var(--color-text-secondary)", whiteSpace: "nowrap" }}>{h}</th>
                    ))}
                  </tr>
                </thead>
                <tbody>
                  {allRuns.map(run => {
                    const cat  = CATEGORIES.find(c => c.key === run.JobCategory?.toLowerCase()) || {};
                    const c    = COLOR_MAP[cat.color] || COLOR_MAP.blue;
                    const s    = STATUS_STYLE[run.Status] || STATUS_STYLE.Pending;
                    return (
                      <tr key={run.Id} style={{ borderBottom: "0.5px solid var(--color-border-tertiary)" }}>
                        <td style={{ padding: "8px", whiteSpace: "nowrap" }}>
                          <div style={{ display: "flex", alignItems: "center", gap: 6 }}>
                            <i className={`ti ${cat.icon || "ti-briefcase"}`} style={{ fontSize: 14, color: c.text }} aria-hidden="true" />
                            <span style={{ fontSize: 11, fontWeight: 500 }}>{cat.label || run.JobCategory}</span>
                          </div>
                        </td>
                        <td style={{ padding: "8px" }}>
                          <div style={{ display: "flex", alignItems: "center", gap: 5, background: s.bg, borderRadius: 12, padding: "2px 7px", width: "fit-content" }}>
                            <div style={{ width: 5, height: 5, borderRadius: "50%", background: s.dot }} />
                            <span style={{ fontSize: 11, color: s.text, fontWeight: 500 }}>{run.Status}</span>
                          </div>
                        </td>
                        <td style={{ padding: "8px", whiteSpace: "nowrap", color: "var(--color-text-secondary)" }}>{timeAgo(run.StartedAt)}</td>
                        <td style={{ padding: "8px", whiteSpace: "nowrap" }}>{dur(run.DurationSeconds)}</td>
                        <td style={{ padding: "8px", textAlign: "right", fontWeight: run.TotalFetched > 0 ? 500 : 400 }}>{fmt(run.TotalFetched)}</td>
                        <td style={{ padding: "8px", textAlign: "right", color: "#27500A", fontWeight: run.TotalInserted > 0 ? 500 : 400 }}>{fmt(run.TotalInserted)}</td>
                        <td style={{ padding: "8px", textAlign: "right" }}>{fmt(run.TotalUpdated)}</td>
                        <td style={{ padding: "8px", textAlign: "right", color: run.TotalErrors > 0 ? "#791F1F" : "inherit" }}>{fmt(run.TotalErrors)}</td>
                        <td style={{ padding: "8px", textAlign: "right" }}>{fmt(run.PagesFetched)}</td>
                        <td style={{ padding: "8px" }}>
                          {run.Status === "Running" && (
                            <button onClick={() => cancelJob(run.Id)} disabled={cancelling[run.Id]}
                              style={{ fontSize: 11, padding: "3px 8px", background: "#FCEBEB", color: "#791F1F", border: "0.5px solid #E24B4A", borderRadius: "var(--border-radius-md)", display: "flex", alignItems: "center", gap: 4 }}>
                              <i className="ti ti-x" style={{ fontSize: 12 }} aria-hidden="true" />
                              {cancelling[run.Id] ? "…" : "Cancel"}
                            </button>
                          )}
                          {run.ErrorMessage && (
                            <span title={run.ErrorMessage} style={{ fontSize: 11, color: "#791F1F", cursor: "help" }}>
                              <i className="ti ti-alert-circle" style={{ fontSize: 13 }} aria-hidden="true" />
                            </span>
                          )}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}

          {/* Pagination */}
          {totalRuns > 15 && (
            <div style={{ display: "flex", justifyContent: "center", gap: 8, marginTop: "1rem" }}>
              <button onClick={() => setRunPage(p => Math.max(1, p - 1))} disabled={runPage === 1} style={{ fontSize: 12, padding: "4px 12px" }}>
                <i className="ti ti-chevron-left" aria-hidden="true" /> Prev
              </button>
              <span style={{ fontSize: 12, color: "var(--color-text-secondary)", alignSelf: "center" }}>
                Page {runPage} of {Math.ceil(totalRuns / 15)}
              </span>
              <button onClick={() => setRunPage(p => p + 1)} disabled={runPage >= Math.ceil(totalRuns / 15)} style={{ fontSize: 12, padding: "4px 12px" }}>
                Next <i className="ti ti-chevron-right" aria-hidden="true" />
              </button>
            </div>
          )}
        </div>
      )}

      {/* ── Trigger Modal ── */}
      {modal && (
        <div style={{ position: "fixed", inset: 0, background: "rgba(0,0,0,0.45)", display: "flex", alignItems: "center", justifyContent: "center", zIndex: 1000 }}
          onClick={e => { if (e.target === e.currentTarget) setModal(null); }}>
          <div style={{ background: "var(--color-background-primary)", borderRadius: "var(--border-radius-lg)", padding: "1.5rem", width: 420, maxWidth: "90vw", boxShadow: "0 4px 24px rgba(0,0,0,0.15)" }}>
            <div style={{ display: "flex", alignItems: "center", justifyContent: "space-between", marginBottom: "1.25rem" }}>
              <div style={{ display: "flex", alignItems: "center", gap: 10 }}>
                <div style={{ width: 32, height: 32, borderRadius: "var(--border-radius-md)", background: COLOR_MAP[modal.color].bg, display: "flex", alignItems: "center", justifyContent: "center" }}>
                  <i className={`ti ${modal.icon}`} style={{ fontSize: 16, color: COLOR_MAP[modal.color].text }} aria-hidden="true" />
                </div>
                <div>
                  <p style={{ margin: 0, fontWeight: 500, fontSize: 14 }}>Trigger {modal.label}</p>
                  <p style={{ margin: 0, fontSize: 11, color: "var(--color-text-secondary)" }}>via {modal.source}</p>
                </div>
              </div>
              <button onClick={() => setModal(null)} style={{ border: "none", background: "none", cursor: "pointer", fontSize: 20, color: "var(--color-text-secondary)", padding: 4 }}>
                <i className="ti ti-x" aria-hidden="true" />
              </button>
            </div>

            <div style={{ display: "grid", gap: 12 }}>
              <div>
                <label style={{ fontSize: 12, color: "var(--color-text-secondary)", display: "block", marginBottom: 4 }}>
                  Hours back: <strong>{triggerInput.hoursBack}h</strong>
                </label>
                <input type="range" min={1} max={168} step={1} value={triggerInput.hoursBack}
                  onChange={e => setTriggerInput(p => ({ ...p, hoursBack: +e.target.value }))} style={{ width: "100%" }} />
                <div style={{ display: "flex", justifyContent: "space-between", fontSize: 10, color: "var(--color-text-tertiary)" }}>
                  <span>1h</span><span>1 week (168h)</span>
                </div>
              </div>

              <div>
                <label style={{ fontSize: 12, color: "var(--color-text-secondary)", display: "block", marginBottom: 4 }}>
                  Max pages: <strong>{triggerInput.maxPages}</strong> (~{triggerInput.maxPages * 10} jobs)
                </label>
                <input type="range" min={1} max={200} step={1} value={triggerInput.maxPages}
                  onChange={e => setTriggerInput(p => ({ ...p, maxPages: +e.target.value }))} style={{ width: "100%" }} />
                <div style={{ display: "flex", justifyContent: "space-between", fontSize: 10, color: "var(--color-text-tertiary)" }}>
                  <span>1</span><span>200 pages</span>
                </div>
              </div>

              <div>
                <label style={{ fontSize: 12, color: "var(--color-text-secondary)", display: "block", marginBottom: 4 }}>
                  Parallel pages: <strong>{triggerInput.parallelPages}</strong>
                </label>
                <input type="range" min={1} max={10} step={1} value={triggerInput.parallelPages}
                  onChange={e => setTriggerInput(p => ({ ...p, parallelPages: +e.target.value }))} style={{ width: "100%" }} />
              </div>

              <div>
                <label style={{ fontSize: 12, color: "var(--color-text-secondary)", display: "block", marginBottom: 4 }}>Search query (optional)</label>
                <input value={triggerInput.searchQuery} onChange={e => setTriggerInput(p => ({ ...p, searchQuery: e.target.value }))}
                  placeholder="e.g. java developer, python, data analyst" style={{ width: "100%", boxSizing: "border-box" }} />
              </div>

              <div>
                <label style={{ fontSize: 12, color: "var(--color-text-secondary)", display: "block", marginBottom: 4 }}>Location</label>
                <input value={triggerInput.location} onChange={e => setTriggerInput(p => ({ ...p, location: e.target.value }))}
                  placeholder="United States" style={{ width: "100%", boxSizing: "border-box" }} />
              </div>

              <div style={{ background: "var(--color-background-secondary)", borderRadius: "var(--border-radius-md)", padding: "8px 12px" }}>
                <p style={{ margin: 0, fontSize: 11, color: "var(--color-text-secondary)" }}>
                  Estimated: ~{Math.round(triggerInput.maxPages * 10)} jobs · {Math.ceil(triggerInput.maxPages / triggerInput.parallelPages)} batch rounds
                </p>
              </div>

              <button onClick={() => triggerFetch(modal.key)} disabled={triggering[modal.key]}
                style={{ width: "100%", background: COLOR_MAP[modal.color].bg, color: COLOR_MAP[modal.color].text, border: `0.5px solid ${COLOR_MAP[modal.color].border}`, fontWeight: 500, display: "flex", alignItems: "center", justifyContent: "center", gap: 8 }}>
                <i className="ti ti-player-play" aria-hidden="true" />
                {triggering[modal.key] ? "Triggering…" : `Trigger ${modal.label}`}
              </button>
            </div>
          </div>
        </div>
      )}

      <style>{`
        @keyframes pulse { 0%,100%{opacity:1} 50%{opacity:0.4} }
      `}</style>
    </div>
  );
}
