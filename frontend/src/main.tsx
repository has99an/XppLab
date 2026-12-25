import React, {
  createContext,
  useContext,
  useEffect,
  useState,
  useCallback,
  lazy,
  Suspense,
} from "react";
import { createRoot } from "react-dom/client";
import {
  BrowserRouter,
  Link,
  NavLink,
  Navigate,
  Route,
  Routes,
  useLocation,
  useNavigate,
  useParams,
  useSearchParams,
} from "react-router-dom";
import {
  BookOpen,
  Braces,
  Terminal,
  Database,
  Layers,
  ChartNoAxesColumn,
  Settings,
  Compass,
  Menu,
  X,
  ChevronRight,
  ArrowRight,
  Sun,
  Moon,
  Monitor,
  LogOut,
  Check,
  Code2,
  Search,
  Play,
  Lightbulb,
  RotateCcw,
  PanelLeft,
  Target,
  Clock,
  BookMarked,
} from "lucide-react";
import Markdown from "react-markdown";
import {
  api,
  clearToken,
  ApiError,
  emptyProgress,
  titleCase,
  type User,
  type Theme,
  type Preferences,
  type Module,
  type ModuleDetail,
  type Lesson,
  type Exercise,
  type ExerciseSummary,
  type Progress,
  type Skill,
  type Reference,
  type Project,
  type Dataset,
  type Execution,
  type Grade,
} from "./api";
import { useLoad } from "./hooks";
import { Output } from "./output";
const LazyEditor = lazy(() =>
  import("./editor").then((m) => ({ default: m.CodeEditor })),
);
function CodeEditor(props: React.ComponentProps<typeof LazyEditor>) {
  const [plain, setPlain] = useState(
    () => localStorage.getItem("xpplab-editor-mode") === "plain",
  );
  function toggle() {
    setPlain((value) => {
      localStorage.setItem("xpplab-editor-mode", value ? "monaco" : "plain");
      return !value;
    });
  }
  return (
    <div className="editor-container">
      <div className="editor-mode">
        <button type="button" className="text-link" onClick={toggle}>
          {plain ? "Use Monaco editor" : "Use plain text editor"}
        </button>
      </div>
      {plain ? (
        <textarea
          aria-label="X++ source editor"
          className="plain-editor"
          style={{ height: props.height ?? "360px", fontSize: props.fontSize }}
          spellCheck={false}
          readOnly={props.readOnly}
          value={props.code}
          onChange={(event) => props.onChange(event.target.value)}
          onKeyDown={(event) => {
            if ((event.ctrlKey || event.metaKey) && event.key === "Enter") {
              event.preventDefault();
              if (event.shiftKey) props.onCheck?.();
              else props.onRun?.();
            }
          }}
        />
      ) : (
        <Suspense fallback={<div className="loading">Loading editor…</div>}>
          <LazyEditor {...props} />
        </Suspense>
      )}
      {plain && props.line && (
        <small className="muted editor-mode" aria-live="polite">
          Trace: line {props.line}
        </small>
      )}
    </div>
  );
}
import "@fontsource/jetbrains-mono/latin-400.css";
import "./style.css";

type Session = {
  user: User | null;
  authLoading: boolean;
  setUser: (u: User | null) => void;
  preferences: Preferences;
  dark: boolean;
  updatePreferences: (p: Partial<Preferences>) => Promise<void>;
  progress: Progress;
  refresh: () => Promise<void>;
};
const SessionContext = createContext<Session>(null!);
const useSession = () => useContext(SessionContext);
function initialTheme(): Theme {
  const t = localStorage.getItem("xpplab-theme");
  return t === "dark" || t === "light" ? t : "system";
}
const navigation = [
  { to: "/dashboard", label: "Overview", Icon: Compass },
  { to: "/learn", label: "Learning path", Icon: BookOpen },
  { to: "/practice", label: "Practice", Icon: Target },
  { to: "/challenges", label: "Challenges", Icon: Code2 },
  { to: "/playground", label: "Playground", Icon: Terminal },
  { to: "/sandbox", label: "F&O sandbox", Icon: Database },
  { to: "/projects", label: "Projects", Icon: Layers },
  { to: "/progress", label: "Progress", Icon: ChartNoAxesColumn },
  { to: "/reference", label: "Reference", Icon: BookMarked },
  { to: "/settings", label: "Settings", Icon: Settings },
];
function SessionProvider({ children }: { children: React.ReactNode }) {
  const [user, setUser] = useState<User | null>(null),
    [authLoading, setAuthLoading] = useState(true),
    [progress, setProgress] = useState<Progress>(emptyProgress);
  const [preferences, setPreferences] = useState<Preferences>({
    theme: initialTheme(),
    editorFontSize: 15,
    reducedMotion: false,
  });
  const [systemDark, setSystemDark] = useState(
    matchMedia("(prefers-color-scheme: dark)").matches,
  );
  const dark =
    preferences.theme === "dark" ||
    (preferences.theme === "system" && systemDark);
  useEffect(() => {
    const q = matchMedia("(prefers-color-scheme: dark)");
    const f = () => setSystemDark(q.matches);
    q.addEventListener("change", f);
    return () => q.removeEventListener("change", f);
  }, []);
  useEffect(() => {
    document.documentElement.dataset.theme = dark ? "dark" : "light";
    document.documentElement.dataset.motion = preferences.reducedMotion
      ? "reduce"
      : "normal";
    localStorage.setItem("xpplab-theme", preferences.theme);
  }, [dark, preferences]);
  useEffect(() => {
    api<User>("/auth/me")
      .then(setUser)
      .catch(() => setUser(null))
      .finally(() => setAuthLoading(false));
  }, []);
  const refresh = useCallback(async () => {
    if (!user) {
      setProgress(emptyProgress);
      return;
    }
    try {
      setProgress(await api<Progress>("/progress"));
    } catch (e) {
      if (e instanceof ApiError && e.status === 401) {
        setUser(null);
        setProgress(emptyProgress);
      }
    }
  }, [user]);
  useEffect(() => {
    void refresh();
    if (user)
      api<Preferences>("/preferences")
        .then(setPreferences)
        .catch(() => {});
  }, [user, refresh]);
  async function updatePreferences(p: Partial<Preferences>) {
    if (user) {
      const next = await api<Preferences>("/preferences", "PATCH", p);
      setPreferences(next);
    } else setPreferences((prev) => ({ ...prev, ...p }));
  }
  return (
    <SessionContext.Provider
      value={{
        user,
        authLoading,
        setUser,
        preferences,
        dark,
        updatePreferences,
        progress,
        refresh,
      }}
    >
      {children}
    </SessionContext.Provider>
  );
}
function Brand() {
  return (
    <Link className="brand" to="/dashboard">
      <span className="brand-mark">
        <Braces size={23} strokeWidth={2.2} />
      </span>
      <span>
        Xpp<span className="brand-green">Lab</span>
      </span>
    </Link>
  );
}
function ThemeControl() {
  const { preferences, updatePreferences } = useSession();
  const [error, setError] = useState("");
  return (
    <div className="theme-control" aria-label="Theme">
      {(
        [
          ["light", Sun],
          ["dark", Moon],
          ["system", Monitor],
        ] as const
      ).map(([id, Icon]) => (
        <button
          key={id}
          title={titleCase(id)}
          aria-label={titleCase(id) + " theme"}
          aria-pressed={preferences.theme === id}
          className={preferences.theme === id ? "selected" : ""}
          onClick={() => {
            setError("");
            void updatePreferences({ theme: id }).catch((e) =>
              setError(e.message),
            );
          }}
        >
          <Icon size={16} />
        </button>
      ))}
      {error && (
        <span role="alert" className="error">
          {error}
        </span>
      )}
    </div>
  );
}
function Shell() {
  const { user, setUser, authLoading } = useSession();
  const [open, setOpen] = useState(false);
  const [error, setError] = useState("");
  const loc = useLocation();
  const navigate = useNavigate();
  useEffect(() => setOpen(false), [loc.pathname]);
  return (
    <div className="app-shell">
      <aside className={"sidebar " + (open ? "open" : "")}>
        <div className="sidebar-head">
          <Brand />
          <button
            className="mobile-only icon-button"
            onClick={() => setOpen(false)}
            aria-label="Close menu"
          >
            <X size={20} />
          </button>
        </div>
        <div className="side-label">LEARNING</div>
        <nav aria-label="Main navigation">
          {navigation.map(({ to, label, Icon }, i) => (
            <React.Fragment key={to}>
              {i === 4 && <div className="side-label">WORKSPACE</div>}
              {i === 7 && <div className="side-label">PERSONAL</div>}
              <NavLink
                to={to}
                className={({ isActive }) =>
                  "nav-link " + (isActive ? "active" : "")
                }
              >
                <Icon size={17} />
                <span>{label}</span>
              </NavLink>
            </React.Fragment>
          ))}
        </nav>
        <div className="sidebar-bottom">
          <div className="engine-label">
            <span className="dot" /> Educational X++ runtime
          </div>
          <ThemeControl />
          {authLoading ? (
            <small>Checking session…</small>
          ) : user ? (
            <div className="user-row">
              <div className="avatar">
                {user.displayName.slice(0, 1).toUpperCase() || "U"}
              </div>
              <div>
                <strong>{user.displayName || user.email}</strong>
                <small>{user.email}</small>
              </div>
              <button
                title="Sign out"
                aria-label="Sign out"
                className="icon-button"
                onClick={async () => {
                  try {
                    await api("/auth/logout", "POST");
                    clearToken();
                    setUser(null);
                    navigate("/login");
                  } catch (e) {
                    setError((e as Error).message);
                  }
                }}
              >
                <LogOut size={17} />
              </button>
            </div>
          ) : (
            <Link className="button primary full" to="/login">
              Sign in <ArrowRight size={15} />
            </Link>
          )}
          {error && (
            <p role="alert" className="error">
              {error}
            </p>
          )}
        </div>
      </aside>
      {open && (
        <button
          className="scrim"
          onClick={() => setOpen(false)}
          aria-label="Close navigation"
        />
      )}
      <div className="main-shell">
        <header className="topbar">
          <button
            className="mobile-only icon-button"
            onClick={() => setOpen(true)}
            aria-label="Open menu"
          >
            <Menu size={23} />
          </button>
          <span className="breadcrumb">
            XppLab <ChevronRight size={13} />{" "}
            {navigation.find((n) => loc.pathname.startsWith(n.to))?.label ??
              "Account"}
          </span>
          <div className="top-actions">
            <Link to="/playground" className="text-link">
              <Terminal size={15} /> Open playground
            </Link>
          </div>
        </header>
        <main id="main-content">
          <Routes>
            <Route path="/" element={<Navigate to="/dashboard" replace />} />
            <Route path="/dashboard" element={<Dashboard />} />
            <Route path="/learn" element={<Learn />} />
            <Route path="/learn/:module" element={<ModulePage />} />
            <Route path="/learn/:module/:id" element={<LessonPage />} />
            <Route path="/practice" element={<Practice />} />
            <Route path="/challenges" element={<Practice independent />} />
            <Route path="/exercise/:id" element={<StandaloneExercise />} />
            <Route path="/playground" element={<Playground />} />
            <Route path="/sandbox" element={<Sandbox />} />
            <Route path="/projects" element={<Projects />} />
            <Route path="/projects/:id" element={<ProjectPage />} />
            <Route path="/progress" element={<ProgressPage />} />
            <Route path="/reference" element={<ReferencePage />} />
            <Route path="/settings" element={<SettingsPage />} />
            <Route path="/login" element={<AuthPage />} />
            <Route path="/register" element={<AuthPage register />} />
            <Route path="/forgot-password" element={<RecoveryPage />} />
            <Route path="/reset-password" element={<RecoveryPage reset />} />
            <Route
              path="*"
              element={
                <div className="page">
                  <h1>Page not found</h1>
                  <Link to="/dashboard">Back to learning</Link>
                </div>
              }
            />
          </Routes>
        </main>
      </div>
    </div>
  );
}
function Loading({
  error,
  loading,
  retry,
}: {
  error: string;
  loading: boolean;
  retry: () => void;
}) {
  return loading ? (
    <div className="loading" role="status">
      Loading…
    </div>
  ) : error ? (
    <div className="notice error" role="alert">
      {error}
      <button onClick={retry}>Try again</button>
    </div>
  ) : null;
}
function PageHeading({
  title,
  description,
  eyebrow,
}: {
  title: string;
  description?: string;
  eyebrow?: string;
}) {
  return (
    <div className="page-heading">
      {eyebrow && <div className="kicker">{eyebrow}</div>}
      <h1>{title}</h1>
      {description && <p>{description}</p>}
    </div>
  );
}
function RequireSignIn() {
  return (
    <div className="notice">
      <strong>Save your learning progress</strong>
      <p>Sign in to submit answers, reveal hints and sync your drafts.</p>
      <Link className="button primary" to="/login">
        Sign in
      </Link>{" "}
      <Link className="button" to="/register">
        Create account
      </Link>
    </div>
  );
}
function Dashboard() {
  const { user, progress } = useSession();
  const m = useLoad(() => api<Module[]>("/modules"), []);
  const catalog = useLoad(() => api<ExerciseSummary[]>("/exercises"), []);
  const complete = progress.lessons.filter((l) => l.completed).length;
  const total = m.data?.reduce((a, b) => a + b.lessonCount, 0) ?? 0;
  const next = catalog.data?.find(
    (e) => !progress.passedExerciseIds.includes(e.id) && e.lessonId,
  );
  const last = [...progress.lessons]
    .sort((a, b) => b.lastVisitedAt.localeCompare(a.lastVisitedAt))
    .find((l) => !l.completed);
  const resume = last
    ? catalog.data?.find((e) => e.lessonId === last.lessonId)
    : next;
  return (
    <div className="page dashboard">
      <PageHeading
        eyebrow="YOUR LEARNING WORKSPACE"
        title={
          user
            ? "Welcome back, " +
              (user.displayName.split(" ")[0] || "learner") +
              "."
            : "Learn X++ by writing it."
        }
        description="Build practical programming skills, from your first variable to business logic in Dynamics 365 F&O."
      />
      <Loading {...m} />
      <div className="hero">
        <div>
          <div className="kicker">CONTINUE LEARNING</div>
          <h2>
            {resume?.lessonTitle ??
              m.data?.[0]?.title ??
              "Programming fundamentals"}
          </h2>
          <p>
            {resume
              ? "Pick up the next concept and practice with the live editor."
              : "Start with a small exercise and build your confidence, one concept at a time."}
          </p>
          <Link
            className="button hero-button"
            to={
              resume
                ? "/learn/" + resume.moduleSlug + "/" + resume.lessonId
                : "/learn"
            }
          >
            {" "}
            {complete ? "Continue learning" : "Start learning"}{" "}
            <ArrowRight size={18} />
          </Link>
        </div>
        <div className="hero-code" aria-hidden="true">
          <span>01</span> <b>int</b> quantity = 10;
          <br />
          <span>02</span> <b>info</b>(quantity);
          <br />
          <span>03</span> <i>// Output: 10</i>
        </div>
      </div>
      <div className="metrics">
        <section>
          <small>Lessons completed</small>
          <strong>
            {complete}
            <span> / {total || "—"}</span>
          </strong>
          <div className="meter">
            <div
              style={{ width: total ? (100 * complete) / total + "%" : "0%" }}
            />
          </div>
        </section>
        <section>
          <small>Exercises passed</small>
          <strong>{progress.passedExerciseIds.length}</strong>
          <p>Practice verified by the engine</p>
        </section>
        <section>
          <small>Reviews due</small>
          <strong>{progress.dueReviews.length}</strong>
          <Link to="/progress">
            Review your skills <ChevronRight size={14} />
          </Link>
        </section>
      </div>
      <div className="section-title">
        <h2>Learning path</h2>
        <Link to="/learn">
          View syllabus <ArrowRight size={16} />
        </Link>
      </div>
      <div className="list-panel">
        {m.data?.slice(0, 4).map((n) => (
          <Link className="module-row" key={n.id} to={"/learn/" + n.slug}>
            <span className="module-num">
              {String(n.order).padStart(2, "0")}
            </span>
            <div>
              <strong>{n.title}</strong>
              <p>{n.description}</p>
            </div>
            <span className="muted row-meta">{n.lessonCount} lessons</span>
            <ChevronRight size={18} />
          </Link>
        ))}
      </div>
      {!user && !m.loading && <RequireSignIn />}
      <div className="section-title">
        <h2>Practice areas</h2>
      </div>
      <div className="work-links">
        {[
          {
            to: "/practice",
            Icon: Target,
            t: "Practice by concept",
            d: "Find exercises for skills you want to strengthen.",
          },
          {
            to: "/sandbox",
            Icon: Database,
            t: "Work with fictional F&O data",
            d: "Explore queries, table buffers and transactions.",
          },
          {
            to: "/playground",
            Icon: Terminal,
            t: "Experiment in the playground",
            d: "Run code and walk through execution traces.",
          },
        ].map(({ to, Icon, t, d }) => (
          <Link to={to} key={to}>
            <Icon size={23} />
            <h3>{t}</h3>
            <p>{d}</p>
            <ArrowRight size={16} />
          </Link>
        ))}
      </div>
    </div>
  );
}
function Learn() {
  const q = useLoad(() => api<Module[]>("/modules"), []);
  const [search, setSearch] = useState("");
  return (
    <div className="page">
      <PageHeading
        title="Learning path"
        description="Follow the curriculum in order, or revisit a concept you need."
      />
      <label className="search">
        <Search size={16} />
        <input
          aria-label="Search modules"
          placeholder="Find a module"
          value={search}
          onChange={(e) => setSearch(e.target.value)}
        />
      </label>
      <Loading {...q} />
      <div className="list-panel">
        {q.data
          ?.filter((m) =>
            (m.title + " " + m.description)
              .toLowerCase()
              .includes(search.toLowerCase()),
          )
          .map((m) => (
            <Link key={m.id} to={"/learn/" + m.slug} className="module-row">
              <span className="module-num">
                {String(m.order).padStart(2, "0")}
              </span>
              <div>
                <strong>{m.title}</strong>
                <p>{m.description}</p>
              </div>
              <span className="muted row-meta">{m.lessonCount} lessons</span>
              <ChevronRight size={18} />
            </Link>
          ))}
      </div>
      {q.data?.length === 0 && <p>No modules are available yet.</p>}
    </div>
  );
}
function ModulePage() {
  const { module } = useParams();
  const { progress } = useSession();
  const q = useLoad(() => api<ModuleDetail>("/modules/" + module), [module]);
  const m = q.data;
  return (
    <div className="page">
      <Link className="back-link" to="/learn">
        ← All modules
      </Link>
      <Loading {...q} />
      {m && (
        <>
          <PageHeading
            eyebrow={"MODULE " + String(m.order).padStart(2, "0")}
            title={m.title}
            description={m.description}
          />
          <div className="objective-list">
            <h3>What you will learn</h3>
            <ul>
              {m.objectives.map((o) => (
                <li key={o}>{o}</li>
              ))}
            </ul>
          </div>
          <div className="section-title">
            <h2>Lessons</h2>
            <small>
              {
                m.lessons.filter((l) =>
                  progress.lessons.some(
                    (p) => p.lessonId === l.id && p.completed,
                  ),
                ).length
              }{" "}
              / {m.lessons.length} complete
            </small>
          </div>
          <div className="list-panel">
            {m.lessons.map((l) => (
              <Link
                key={l.id}
                to={"/learn/" + module + "/" + l.id}
                className="module-row"
              >
                <span className="module-num">
                  {progress.lessons.some(
                    (p) => p.lessonId === l.id && p.completed,
                  ) ? (
                    <Check size={19} />
                  ) : (
                    String(l.order).padStart(2, "0")
                  )}
                </span>
                <div>
                  <strong>{l.title}</strong>
                  <p>{l.objective}</p>
                </div>
                <span className="muted row-meta">{l.estimatedMinutes} min</span>
                <ChevronRight size={18} />
              </Link>
            ))}
          </div>
        </>
      )}
    </div>
  );
}
function LessonPage() {
  const { id, module } = useParams();
  const q = useLoad(() => api<Lesson>("/lessons/" + id), [id]);
  const mod = useLoad(() => api<ModuleDetail>("/modules/" + module), [module]);
  const [search, setSearch] = useSearchParams();
  const { progress } = useSession();
  const l = q.data;
  const selected =
    l?.exercises.find((e) => e.id === search.get("exercise")) ??
    l?.exercises.find((e) => !progress.passedExerciseIds.includes(e.id)) ??
    l?.exercises[0];
  const index = l?.exercises.findIndex((e) => e.id === selected?.id) ?? -1;
  const nextLesson =
    mod.data?.lessons[
      (mod.data.lessons.findIndex((x) => x.id === id) ?? -1) + 1
    ];
  const [showSyllabus, setShowSyllabus] = useState(true);
  return (
    <>
      <Loading {...q} />
      {l && (
        <div className="lesson-page">
          <div className="lesson-bar">
            <Link to={"/learn/" + module}>← {mod.data?.title ?? "Module"}</Link>
            <span className="muted">
              {l.estimatedMinutes} min ·{" "}
              {l.compatibility === "design-reading"
                ? "Design & reading"
                : "Educational runtime"}
            </span>
            <button
              className="icon-button"
              onClick={() => setShowSyllabus((v) => !v)}
              aria-label="Toggle lesson outline"
            >
              <PanelLeft size={18} />
            </button>
          </div>
          <div className={"lesson-grid " + (!showSyllabus ? "no-outline" : "")}>
            {showSyllabus && (
              <aside className="lesson-outline">
                <div className="kicker">LESSON {l.order}</div>
                <h3>{l.title}</h3>
                {l.exercises.map((e, i) => (
                  <button
                    key={e.id}
                    className={
                      "outline-step " + (e.id === selected?.id ? "current" : "")
                    }
                    onClick={() => setSearch({ exercise: e.id })}
                  >
                    <span>
                      {progress.passedExerciseIds.includes(e.id) ? (
                        <Check size={16} />
                      ) : (
                        String(i + 1).padStart(2, "0")
                      )}
                    </span>
                    <span>
                      {e.type === "code"
                        ? e.isIndependent
                          ? "Independent code"
                          : "Guided code"
                        : titleCase(e.type)}
                      <small>{e.isMandatory ? "Required" : "Optional"}</small>
                    </span>
                  </button>
                ))}
              </aside>
            )}
            <article className="lesson-theory">
              <div className="kicker">CONCEPT</div>
              <h1>{l.title}</h1>
              <p className="objective">{l.objective}</p>
              <Markdown>{l.theoryMarkdown}</Markdown>
              {l.exampleCode && (
                <>
                  <h3>Worked example</h3>
                  <pre className="example">{l.exampleCode}</pre>
                  <Link
                    className="text-link"
                    to={"/playground?code=" + encodeURIComponent(l.exampleCode)}
                  >
                    <Play size={14} /> Try example in playground
                  </Link>
                </>
              )}
              <div className="lesson-next">
                {index < l.exercises.length - 1 ? (
                  <button
                    onClick={() =>
                      setSearch({ exercise: l.exercises[index + 1].id })
                    }
                  >
                    Next exercise <ChevronRight size={15} />
                  </button>
                ) : nextLesson ? (
                  <Link
                    className="button"
                    to={"/learn/" + module + "/" + nextLesson.id}
                  >
                    Next lesson <ChevronRight size={15} />
                  </Link>
                ) : (
                  <Link className="button" to={"/learn/" + module}>
                    Back to syllabus
                  </Link>
                )}
              </div>
            </article>
            {selected && <ExercisePanel key={selected.id} id={selected.id} />}
          </div>
        </div>
      )}
    </>
  );
}
function ExercisePanel({ id }: { id: string }) {
  const q = useLoad(() => api<Exercise>("/exercises/" + id), [id]);
  return (
    <section className="exercise-panel">
      <Loading {...q} />
      {q.data && <ExerciseTask key={q.data.id} exercise={q.data} />}
    </section>
  );
}
function ExerciseTask({ exercise: e }: { exercise: Exercise }) {
  const { user, progress, dark, preferences, refresh } = useSession();
  const [code, setCode] = useState(e.starterCode),
    [answer, setAnswer] = useState("");
  const [execution, setExecution] = useState<Execution | null>(null),
    [grade, setGrade] = useState<Grade | null>(null),
    [step, setStep] = useState(0),
    [busy, setBusy] = useState(false),
    [error, setError] = useState(""),
    [hintLevel, setHintLevel] = useState(0),
    [hint, setHint] = useState(""),
    [draftReady, setDraftReady] = useState(!user),
    [saveStatus, setSaveStatus] = useState(""),
    [revision, setRevision] = useState(0),
    [tutorOpen, setTutorOpen] = useState(false);
  const storageKey = "xpplab-draft:" + (user?.userId ?? "guest") + ":" + e.id;
  const codeTask = e.type === "code" || e.type === "debug";
  useEffect(() => {
    let active = true;
    setDraftReady(false);
    const local = localStorage.getItem(storageKey);
    if (!user) {
      if (local !== null) setCode(local);
      setDraftReady(true);
      return;
    }
    api<{ code: string; revision: number; hintLevel: number }>(
      "/exercises/" + e.id + "/draft",
    )
      .then((d) => {
        if (active) {
          setCode(local ?? d.code);
          setRevision(d.revision);
          setHintLevel(d.hintLevel);
          setDraftReady(true);
        }
      })
      .catch((err) => {
        if (active) {
          if (local !== null) setCode(local);
          setError(err.message);
          setSaveStatus("Local draft only");
          setDraftReady(true);
        }
      });
    return () => {
      active = false;
    };
  }, [e.id, user?.userId, storageKey]);
  const [dirty, setDirty] = useState(false);
  useEffect(() => {
    if (!draftReady || !dirty || !codeTask) return;
    localStorage.setItem(storageKey, code);
    if (!user) return;
    let active = true;
    setSaveStatus("Saving…");
    const t = setTimeout(() => {
      api<{ revision: number }>("/exercises/" + e.id + "/draft", "PUT", {
        code,
        expectedRevision: revision,
      })
        .then((d) => {
          if (active) {
            setRevision(d.revision);
            setSaveStatus("Saved");
            setDirty(false);
            localStorage.removeItem(storageKey);
          }
        })
        .catch((err: Error) => {
          if (active)
            setSaveStatus(
              err instanceof ApiError && err.status === 409
                ? "Conflict · local draft retained"
                : "Saved locally · sync unavailable",
            );
        });
    }, 800);
    return () => {
      active = false;
      clearTimeout(t);
    };
  }, [
    code,
    dirty,
    draftReady,
    user?.userId,
    e.id,
    revision,
    storageKey,
    codeTask,
  ]);
  function changeCode(v: string) {
    setCode(v);
    setGrade(null);
    setDirty(true);
    localStorage.setItem(storageKey, v);
  }
  async function run(trace = false) {
    if (busy) return;
    setBusy(true);
    setError("");
    try {
      const result = await api<Execution>("/execution/run", "POST", {
        code,
        mode: trace ? "trace" : "output",
      });
      setExecution(result);
      setStep(0);
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  }
  async function check() {
    if (busy || !user) return;
    setBusy(true);
    setError("");
    try {
      const result = await api<Grade>("/exercises/" + e.id + "/check", "POST", {
        code: codeTask ? code : "",
        answer: codeTask ? "" : answer,
        clientAttemptId: crypto.randomUUID(),
      });
      setGrade(result);
      setDirty(false);
      localStorage.removeItem(storageKey);
      const d = await api<{ revision: number }>(
        "/exercises/" + e.id + "/draft",
      );
      setRevision(d.revision);
      setSaveStatus("Saved");
      await refresh();
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  }
  async function reveal() {
    setError("");
    try {
      const d = await api<{ level: number; body: string }>(
        "/exercises/" + e.id + "/hints/" + Math.min(e.hintCount, hintLevel + 1),
        "POST",
      );
      setHintLevel(d.level);
      setHint(d.body);
    } catch (e) {
      setError((e as Error).message);
    }
  }
  return (
    <>
      <div className="exercise-instruction">
        <div className="row spread">
          <span className="kicker">
            {e.isIndependent ? "Independent exercise" : "Guided exercise"} ·{" "}
            {titleCase(e.type)}
          </span>
          {progress.passedExerciseIds.includes(e.id) && (
            <span className="success row">
              <Check size={16} /> Passed
            </span>
          )}
        </div>
        <Markdown>{e.prompt}</Markdown>
      </div>
      {codeTask ? (
        <>
          <div className="pane-title">
            <Code2 size={16} /> Exercise.xpp{" "}
            <span className="muted">{saveStatus || "X++"}</span>
          </div>
          <CodeEditor
            code={code}
            onChange={changeCode}
            dark={dark}
            fontSize={preferences.editorFontSize}
            diagnostics={execution?.diagnostics ?? grade?.diagnostics}
            line={execution?.trace?.[step]?.line}
            onRun={() => void run()}
            onCheck={() => void check()}
            height="min(43vh, 390px)"
            readOnly={!draftReady}
          />
          <div className="action-bar">
            <button
              title="Reset code"
              onClick={() => {
                if (confirm("Reset this exercise to the starter code?")) {
                  changeCode(e.starterCode);
                  setExecution(null);
                }
              }}
            >
              <RotateCcw size={15} />
              <span>Reset</span>
            </button>
            <button
              disabled={busy || !draftReady}
              onClick={() => void run(true)}
            >
              Trace
            </button>
            <button disabled={busy || !draftReady} onClick={() => void run()}>
              <Play size={15} /> Run
            </button>
            <button
              className="primary"
              disabled={busy || !user || !draftReady}
              onClick={() => void check()}
            >
              Check code <ArrowRight size={16} />
            </button>
          </div>
          <Output execution={execution} step={step} setStep={setStep} />
        </>
      ) : (
        <div className="answer-area">
          {e.options.length > 0 ? (
            <fieldset>
              <legend>Select your answer</legend>
              {e.options.map((o, i) => (
                <label
                  className={"choice " + (answer === o ? "chosen" : "")}
                  key={i}
                >
                  <input
                    type="radio"
                    name={"answer-" + e.id}
                    checked={answer === o}
                    onChange={() => {
                      setAnswer(o);
                      setGrade(null);
                    }}
                  />
                  {o}
                </label>
              ))}
            </fieldset>
          ) : (
            <label>
              {e.type === "predict" ? "Predicted output" : "Your answer"}
              <textarea
                value={answer}
                onChange={(event) => {
                  setAnswer(event.target.value);
                  setGrade(null);
                }}
                rows={4}
                placeholder={
                  e.type === "reorder" ? "Example: 2|1|3" : "Enter your answer"
                }
              />
            </label>
          )}
          <button
            disabled={!user || busy || !answer.trim()}
            className="primary"
            onClick={() => void check()}
          >
            Check answer <ArrowRight size={16} />
          </button>
        </div>
      )}
      {error && (
        <div className="notice error" role="alert">
          {error}
        </div>
      )}
      {grade && (
        <div
          className={"grade " + (grade.passed ? "passed" : "failed")}
          role="status"
        >
          <strong>
            {grade.passed
              ? "Correct — exercise passed."
              : "Not quite. Try again."}
          </strong>
          <ul>
            {grade.publicResults.map((r, i) => (
              <li key={i}>
                {r.passed ? "✓" : "×"} {r.message}
              </li>
            ))}
            {grade.diagnostics.map((d, i) => (
              <li key={"d" + i}>{d.message}</li>
            ))}
          </ul>
          {!grade.passed && grade.publicResults.every((r) => r.passed) && (
            <p>A hidden check did not pass. Review the required behavior.</p>
          )}
        </div>
      )}
      {!user && <RequireSignIn />}
      {user && (
        <div className="hint-area">
          <div className="row spread">
            <button
              disabled={(hintLevel >= e.hintCount && !!hint) || !e.hintCount}
              onClick={() => void reveal()}
            >
              <Lightbulb size={16} />{" "}
              {hintLevel === 0
                ? "Get a hint"
                : hintLevel >= e.hintCount
                  ? "Show final hint"
                  : "Next hint"}{" "}
              ({hintLevel}/{e.hintCount})
            </button>
            <button onClick={() => setTutorOpen((v) => !v)}>
              {tutorOpen ? "Close tutor" : "Tutor"}
            </button>
          </div>
          {hint && <Markdown>{hint}</Markdown>}
          {tutorOpen && <Tutor exerciseId={e.id} code={codeTask ? code : ""} />}
        </div>
      )}
    </>
  );
}
function Tutor({ exerciseId, code }: { exerciseId: string; code: string }) {
  const availability = useLoad(
    () => api<{ aiAvailable: boolean }>("/tutor/status"),
    [],
  );
  const [useAi, setUseAi] = useState(false);
  const [message, setMessage] = useState(""),
    [items, setItems] = useState<{ role: string; text: string }[]>([]),
    [busy, setBusy] = useState(false),
    [error, setError] = useState("");
  async function send(e: React.FormEvent) {
    e.preventDefault();
    if (!message.trim()) return;
    const text = message;
    setMessage("");
    setBusy(true);
    setError("");
    setItems((v) => [...v, { role: "You", text }]);
    try {
      const d = await api<{ explanation: string; provider?: string }>(
        "/tutor/messages",
        "POST",
        { message: text, exerciseId, useAi, ...(useAi ? { code } : {}) },
      );
      setItems((v) => [
        ...v,
        {
          role: d.provider === "openai" ? "AI tutor" : "Course guide",
          text: d.explanation,
        },
      ]);
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  }
  return (
    <div className="tutor">
      <h3>Course guide</h3>
      <small>
        {availability.data?.aiAvailable
          ? "Use the local guide or opt in to AI assistance."
          : "Rule-based course guide, not AI."}{" "}
        Do not enter employer or confidential code.
      </small>
      {items.map((i, n) => (
        <div className="tutor-message" key={n}>
          <strong>{i.role}</strong>
          <Markdown>{i.text}</Markdown>
        </div>
      ))}
      {error && <p className="error">{error}</p>}
      <form onSubmit={send}>
        <label>
          What are you stuck on?
          <textarea
            rows={2}
            value={message}
            onChange={(e) => setMessage(e.target.value)}
            maxLength={2000}
          />
        </label>
        {availability.data?.aiAvailable && (
          <label className="row">
            <input
              type="checkbox"
              checked={useAi}
              onChange={(e) => setUseAi(e.target.checked)}
            />{" "}
            Send my question, public lesson context and current editor code to
            OpenAI for AI assistance.
          </label>
        )}
        <button className="primary" disabled={busy || !message.trim()}>
          {useAi ? "Ask AI tutor" : "Ask guide"}
        </button>
      </form>
    </div>
  );
}
function StandaloneExercise() {
  const { id } = useParams();
  return (
    <div className="page narrow">
      <Link className="back-link" to="/practice">
        ← Back to practice
      </Link>
      <PageHeading title="Practice exercise" />
      {id && <ExercisePanel key={id} id={id} />}
    </div>
  );
}
function Practice({ independent = false }: { independent?: boolean }) {
  const [params] = useSearchParams();
  const [skill, setSkill] = useState(params.get("skill") ?? ""),
    [difficulty, setDifficulty] = useState(""),
    [type, setType] = useState(""),
    [search, setSearch] = useState(""),
    [page, setPage] = useState(1);
  const skills = useLoad(() => api<Skill[]>("/skills"), []);
  const q = useLoad(
    () =>
      api<ExerciseSummary[]>(
        "/exercises?" +
          new URLSearchParams({
            skill,
            difficulty,
            type,
            ...(independent ? { independent: "true" } : {}),
          }),
      ),
    [skill, difficulty, type, independent],
  );
  const { progress } = useSession();
  useEffect(() => setPage(1), [skill, difficulty, type, search, independent]);
  const rows = (q.data ?? []).filter((e) =>
    (e.lessonTitle + " " + e.prompt)
      .toLowerCase()
      .includes(search.toLowerCase()),
  );
  return (
    <div className="page">
      <PageHeading
        title={independent ? "Independent challenges" : "Practice"}
        description={
          independent
            ? "Solve exercises without hints to demonstrate your understanding."
            : "Build confidence through focused coding and concept exercises."
        }
      />
      <div className="filters">
        <label>
          Skill
          <select value={skill} onChange={(e) => setSkill(e.target.value)}>
            <option value="">All skills</option>
            {skills.data?.map((s) => (
              <option key={s.id} value={s.slug}>
                {s.title}
              </option>
            ))}
          </select>
        </label>
        <label>
          Difficulty
          <select
            value={difficulty}
            onChange={(e) => setDifficulty(e.target.value)}
          >
            <option value="">All levels</option>
            {["beginner", "intermediate", "advanced"].map((s) => (
              <option key={s}>{s}</option>
            ))}
          </select>
        </label>
        <label>
          Type
          <select value={type} onChange={(e) => setType(e.target.value)}>
            <option value="">All types</option>
            {["code", "predict", "multiple-choice", "fill", "reorder"].map(
              (s) => (
                <option key={s} value={s}>
                  {titleCase(s)}
                </option>
              ),
            )}
          </select>
        </label>
        <label>
          Search
          <input
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder="Search exercises"
          />
        </label>
      </div>
      <Loading {...q} />
      <div className="section-title">
        <h2>{rows.length} exercises</h2>
      </div>
      <div className="list-panel">
        {rows.slice((page - 1) * 20, page * 20).map((e) => (
          <Link className="module-row" key={e.id} to={"/exercise/" + e.id}>
            <span className="module-num">
              {progress.passedExerciseIds.includes(e.id) ? (
                <Check size={18} />
              ) : (
                <Code2 size={18} />
              )}
            </span>
            <div>
              <strong>
                {e.lessonTitle ?? titleCase(e.slug)} · {titleCase(e.type)}
              </strong>
              <p>{e.prompt?.split("\n")[0]}</p>
            </div>
            <span className="row-meta muted">{e.difficulty}</span>
            <ChevronRight size={18} />
          </Link>
        ))}
      </div>
      {q.data && !rows.length && <p>No matching exercises.</p>}
      <div className="row spread">
        <button disabled={page === 1} onClick={() => setPage((v) => v - 1)}>
          Previous
        </button>
        <small>
          Page {page} / {Math.max(1, Math.ceil(rows.length / 20))}
        </small>
        <button
          disabled={page * 20 >= rows.length}
          onClick={() => setPage((v) => v + 1)}
        >
          Next
        </button>
      </div>
    </div>
  );
}
function RunWorkspace({
  initial,
  project,
}: {
  initial: string;
  project?: { id: string; milestoneId: string; onSubmitted?: () => void };
}) {
  const { dark, preferences, user } = useSession();
  const [code, setCode] = useState(initial),
    [execution, setExecution] = useState<Execution | null>(null),
    [step, setStep] = useState(0),
    [busy, setBusy] = useState(false),
    [error, setError] = useState(""),
    [result, setResult] = useState<Grade | null>(null);
  async function run(trace = false) {
    if (busy) return;
    setBusy(true);
    setError("");
    try {
      setExecution(
        await api<Execution>("/execution/run", "POST", {
          code,
          mode: trace ? "trace" : "output",
        }),
      );
      setStep(0);
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  }
  async function submit() {
    if (!project || !user) return;
    setBusy(true);
    setError("");
    try {
      setResult(
        await api<Grade>("/projects/" + project.id + "/submissions", "POST", {
          code,
          milestoneId: project.milestoneId,
        }),
      );
      project.onSubmitted?.();
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  }
  return (
    <div className="run-workspace">
      <div className="pane-title">
        <Code2 size={16} /> Workspace.xpp{" "}
        <span className="muted">X++ educational subset</span>
      </div>
      <CodeEditor
        code={code}
        onChange={(v) => {
          setCode(v);
          setResult(null);
        }}
        dark={dark}
        fontSize={preferences.editorFontSize}
        diagnostics={execution?.diagnostics}
        line={execution?.trace?.[step]?.line}
        onRun={() => void run()}
        onCheck={() => void submit()}
        height="360px"
      />
      <div className="action-bar">
        <button
          onClick={() => {
            if (confirm("Reset workspace code?")) {
              setCode(initial);
              setExecution(null);
              setResult(null);
            }
          }}
        >
          <RotateCcw size={15} /> Reset
        </button>
        <button disabled={busy} onClick={() => void run(true)}>
          Trace execution
        </button>
        <button disabled={busy} className="primary" onClick={() => void run()}>
          <Play size={15} /> Run code
        </button>
        {project && (
          <button disabled={busy || !user} onClick={() => void submit()}>
            Submit milestone
          </button>
        )}
      </div>
      {error && <div className="notice error">{error}</div>}
      {result && (
        <div
          role="status"
          className={"grade " + (result.passed ? "passed" : "failed")}
        >
          <strong>
            {result.passed
              ? "Milestone checks passed"
              : "Milestone checks failed"}
          </strong>
          {result.publicResults.map((r, i) => (
            <p key={i}>{r.message}</p>
          ))}
        </div>
      )}
      <Output execution={execution} step={step} setStep={setStep} />
    </div>
  );
}
function Playground() {
  const [params] = useSearchParams();
  const initial =
    params.get("code") ??
    "int total = 0;\nint i;\nfor (i = 1; i <= 5; i++)\n{\n    total += i;\n}\ninfo(total);";
  return (
    <div className="page">
      <PageHeading
        title="Playground"
        description="Explore the supported X++ subset. Run snippets and inspect the actual execution trace."
      />
      <RunWorkspace key={initial} initial={initial} />
      <p className="muted">
        This is an isolated educational interpreter, not Microsoft's X++
        compiler.
      </p>
    </div>
  );
}
function Sandbox() {
  const q = useLoad(() => api<Dataset[]>("/sandbox/datasets"), []);
  const [table, setTable] = useState(""),
    [company, setCompany] = useState("All companies");
  const tables = q.data?.[0]
    ? (JSON.parse(q.data[0].fixtureJson) as Record<
        string,
        Record<string, unknown>[]
      >)
    : {};
  const selected = table || Object.keys(tables)[0] || "";
  const allRows = tables[selected] ?? [];
  const rows = allRows.filter(
    (r) =>
      company === "All companies" ||
      String(r.DataAreaId ?? r.dataAreaId ?? "").toUpperCase() === company,
  );
  const cols = Object.keys(allRows[0] ?? {});
  return (
    <div className="page">
      <PageHeading
        title="F&O sandbox"
        description="Practice database programming using isolated, fictional application tables. Every run starts with a fresh copy."
      />
      <Loading {...q} />
      <div className="sandbox-grid">
        <aside className="table-tree">
          <h3>
            <Database size={16} /> Tables
          </h3>
          {Object.keys(tables).map((t) => (
            <button
              key={t}
              className={selected === t ? "selected" : ""}
              onClick={() => setTable(t)}
            >
              {t}
            </button>
          ))}
        </aside>
        <section className="data-panel">
          <div className="row spread">
            <strong>{selected || "No dataset"}</strong>
            <select
              aria-label="Company"
              value={company}
              onChange={(e) => setCompany(e.target.value)}
            >
              {["All companies", "USMF", "CEEU"].map((c) => (
                <option key={c}>{c}</option>
              ))}
            </select>
          </div>
          <div className="table-scroll">
            <table>
              <thead>
                <tr>
                  {cols.map((c) => (
                    <th key={c}>{c}</th>
                  ))}
                </tr>
              </thead>
              <tbody>
                {rows.map((r, i) => (
                  <tr key={i}>
                    {cols.map((c) => (
                      <td key={c}>{String(r[c] ?? "")}</td>
                    ))}
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <small>{rows.length} fictional records</small>
        </section>
      </div>
      <h2>Query workspace</h2>
      <RunWorkspace
        initial={
          "CustTable customer;\nwhile select customer\n{\n    info(customer.AccountNum);\n}"
        }
      />
    </div>
  );
}
function Projects() {
  const q = useLoad(() => api<Project[]>("/projects"), []);
  return (
    <div className="page">
      <PageHeading
        title="Projects"
        description="Apply your skills to fictional F&O business scenarios with deterministic milestone checks."
      />
      <Loading {...q} />
      <div className="list-panel">
        {q.data?.map((p) => (
          <Link key={p.id} className="module-row" to={"/projects/" + p.id}>
            <span className="module-num">
              <Layers size={21} />
            </span>
            <div>
              <strong>{p.title}</strong>
              <p>{p.description}</p>
            </div>
            <small>
              {p.milestoneCount} milestones · {p.difficulty}
            </small>
            <ChevronRight size={18} />
          </Link>
        ))}
      </div>
    </div>
  );
}
function ProjectPage() {
  const { id } = useParams();
  const q = useLoad(() => api<Project>("/projects/" + id), [id]);
  const { user } = useSession();
  const submissions = useLoad(
    () =>
      user
        ? api<
            {
              id: string;
              milestoneId: string;
              passed: boolean;
              code: string;
              createdAt: string;
            }[]
          >("/projects/" + id + "/submissions")
        : Promise.resolve([]),
    [id, user?.userId],
  );
  const [updatedSubmissions, setUpdatedSubmissions] =
    useState<typeof submissions.data>();
  useEffect(() => setUpdatedSubmissions(undefined), [id, user?.userId]);
  async function reloadSubmissions() {
    try {
      setUpdatedSubmissions(
        await api<NonNullable<typeof submissions.data>>(
          "/projects/" + id + "/submissions",
        ),
      );
    } catch {}
  }
  const history = updatedSubmissions ?? submissions.data;
  const [active, setActive] = useState("");
  const p = q.data;
  const milestone =
    p?.milestones?.find((m) => m.id === active) ?? p?.milestones?.[0];
  return (
    <div className="page">
      <Link className="back-link" to="/projects">
        ← Projects
      </Link>
      <Loading {...q} />
      {p && (
        <>
          <PageHeading title={p.title} description={p.description} />
          <div className="objective-list">
            <h3>Project rubric</h3>
            <ul>
              {p.rubric?.map((r) => (
                <li key={r}>{r}</li>
              ))}
            </ul>
          </div>
          <div className="filters">
            {p.milestones?.map((m) => (
              <button
                className={m.id === milestone?.id ? "primary" : ""}
                key={m.id}
                onClick={() => setActive(m.id)}
              >
                {history?.some((s) => s.milestoneId === m.id && s.passed) && (
                  <Check size={16} />
                )}
                {m.order}. {m.title}
              </button>
            ))}
          </div>
          {milestone && (
            <>
              <h2>{milestone.title}</h2>
              <p>{milestone.description}</p>
              <Loading {...submissions} />
              {(!submissions.loading || submissions.data) && (
                <RunWorkspace
                  key={milestone.id}
                  initial={
                    history?.find((s) => s.milestoneId === milestone.id)
                      ?.code ?? "// Write your solution here\n"
                  }
                  project={{
                    id: p.id,
                    milestoneId: milestone.id,
                    onSubmitted: () => {
                      void reloadSubmissions();
                    },
                  }}
                />
              )}
              {history?.filter((s) => s.milestoneId === milestone.id).length ? (
                <div className="list-panel">
                  <h3>Submission history</h3>
                  {history!
                    .filter((s) => s.milestoneId === milestone.id)
                    .slice(0, 5)
                    .map((s) => (
                      <div key={s.id} className="module-row">
                        <span className={s.passed ? "success" : "muted"}>
                          {s.passed ? "Passed" : "Try again"}
                        </span>
                        <span>{new Date(s.createdAt).toLocaleString()}</span>
                      </div>
                    ))}
                </div>
              ) : null}
            </>
          )}
        </>
      )}
    </div>
  );
}
function ProgressPage() {
  const { user, progress } = useSession();
  const skills = useLoad(() => api<Skill[]>("/skills"), []);
  const [review, setReview] = useState(false);
  const count = progress.skills.filter(
    (s) => s.score >= 80 && s.independentPasses >= 3,
  ).length;
  return (
    <div className="page">
      <PageHeading
        title="Your progress"
        description="Measure independent understanding separately from completing lessons."
      />
      {!user ? (
        <RequireSignIn />
      ) : (
        <>
          <div className="metrics">
            <section>
              <small>Mastered skills</small>
              <strong>{count}</strong>
            </section>
            <section>
              <small>Completed lessons</small>
              <strong>
                {progress.lessons.filter((l) => l.completed).length}
              </strong>
            </section>
            <section>
              <small>Reviews due</small>
              <strong>{progress.dueReviews.length}</strong>
              <button onClick={() => setReview((v) => !v)}>
                {review ? "Hide reviews" : "Show reviews"}
              </button>
            </section>
          </div>
          {review && (
            <div className="list-panel">
              {progress.dueReviews.length ? (
                progress.dueReviews.map((r) => (
                  <Link
                    className="module-row"
                    key={r.id}
                    to={"/exercise/" + r.exerciseSlug}
                  >
                    <Clock size={17} /> Review exercise{" "}
                    <span className="muted">
                      {new Date(r.dueAt).toLocaleDateString()}
                    </span>
                    <ChevronRight size={16} />
                  </Link>
                ))
              ) : (
                <p className="notice">No reviews due.</p>
              )}
            </div>
          )}
          <div className="section-title">
            <h2>Skill mastery</h2>
            <small>Mastery: 80+ and 3 distinct independent passes</small>
          </div>
          <Loading {...skills} />
          <div className="skill-list">
            {skills.data?.map((s) => {
              const p = progress.skills.find((x) => x.skillId === s.id);
              return (
                <div className="skill" key={s.id}>
                  <div>
                    <strong>{s.title}</strong>
                    <small>
                      {p?.independentPasses ?? 0} independent passes
                    </small>
                  </div>
                  <div className="meter">
                    <div style={{ width: (p?.score ?? 0) + "%" }} />
                  </div>
                  <span>{p?.score ?? 0}%</span>
                  <Link to={"/practice?skill=" + s.slug} className="text-link">
                    Practice <ChevronRight size={14} />
                  </Link>
                </div>
              );
            })}
          </div>
          <h2>Recent submissions</h2>
          {progress.recentAttempts.length ? (
            progress.recentAttempts.map((r, i) => (
              <Link
                className="module-row"
                key={i}
                to={"/exercise/" + r.exerciseId}
              >
                {r.passed ? <Check size={18} /> : <X size={18} />}
                <div>
                  <strong>{r.passed ? "Passed" : "Needs practice"}</strong>
                  <p>{new Date(r.createdAt).toLocaleString()}</p>
                </div>
                <small>{r.hintsUsed} hints</small>
              </Link>
            ))
          ) : (
            <p className="muted">Your attempts will appear here.</p>
          )}
        </>
      )}
    </div>
  );
}
function ReferencePage() {
  const q = useLoad(() => api<Reference[]>("/reference"), []);
  const [search, setSearch] = useState(""),
    [category, setCategory] = useState("");
  const rows = (q.data ?? []).filter(
    (r) =>
      (!category || r.category === category) &&
      [r.title, r.description, r.syntax]
        .join(" ")
        .toLowerCase()
        .includes(search.toLowerCase()),
  );
  return (
    <div className="page">
      <PageHeading
        title="X++ reference"
        description="Search language concepts and check educational runtime support."
      />
      <div className="filters">
        <label>
          Search
          <input
            value={search}
            placeholder="Search syntax"
            onChange={(e) => setSearch(e.target.value)}
          />
        </label>
        <label>
          Category
          <select
            value={category}
            onChange={(e) => setCategory(e.target.value)}
          >
            <option value="">All categories</option>
            {Array.from(new Set(q.data?.map((r) => r.category) ?? [])).map(
              (c) => (
                <option key={c}>{c}</option>
              ),
            )}
          </select>
        </label>
      </div>
      <Loading {...q} />
      <div className="reference-list">
        {rows.map((r) => (
          <article key={r.id}>
            <div className="row spread">
              <h2>{r.title}</h2>
              <small className={r.supported ? "success" : "muted"}>
                {r.supported ? "Runtime subset" : "Reading only"}
              </small>
            </div>
            <p>{r.description}</p>
            {r.syntax && <pre className="example">{r.syntax}</pre>}
            <p className="muted">{r.notes}</p>
          </article>
        ))}
      </div>
      {!q.loading && !rows.length && <p>No matching reference entries.</p>}
    </div>
  );
}
function AuthPage({ register = false }: { register?: boolean }) {
  const { user, setUser, authLoading } = useSession();
  const navigate = useNavigate();
  const [email, setEmail] = useState(""),
    [name, setName] = useState(""),
    [password, setPassword] = useState(""),
    [error, setError] = useState(""),
    [busy, setBusy] = useState(false);
  if (user) return <Navigate to="/dashboard" replace />;
  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError("");
    try {
      const u = await api<User>(
        register ? "/auth/register" : "/auth/login",
        "POST",
        { email, password, ...(register ? { displayName: name } : {}) },
      );
      clearToken();
      setUser(u);
      navigate("/dashboard");
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  }
  return (
    <div className="auth-page">
      <div className="auth-form">
        <PageHeading
          title={register ? "Create your account" : "Welcome back."}
          description={
            register
              ? "Start learning and save every step of your progress."
              : "Sign in to your learning workspace."
          }
        />
        <form onSubmit={submit}>
          {register && (
            <label>
              Display name
              <input
                value={name}
                onChange={(e) => setName(e.target.value)}
                required
                maxLength={100}
                autoComplete="name"
              />
            </label>
          )}
          <label>
            Email address
            <input
              type="email"
              autoComplete="email"
              value={email}
              onChange={(e) => setEmail(e.target.value)}
              required
            />
          </label>
          <label>
            Password
            <input
              type="password"
              autoComplete={register ? "new-password" : "current-password"}
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              required
              minLength={8}
            />
          </label>
          {register && (
            <small>
              At least 8 characters, including uppercase, lowercase, a digit and
              a symbol.
            </small>
          )}
          {error && (
            <div className="notice error" role="alert">
              {error}
            </div>
          )}
          <button className="primary full" disabled={busy || authLoading}>
            {busy ? "Please wait…" : register ? "Create account" : "Sign in"}
            <ArrowRight size={18} />
          </button>
        </form>
        {!register && (
          <p>
            <Link to="/forgot-password">Forgot your password?</Link>
          </p>
        )}
        <p>
          {register ? "Already registered?" : "New to XppLab?"}{" "}
          <Link to={register ? "/login" : "/register"}>
            {register ? "Sign in" : "Create an account"}
          </Link>
        </p>
      </div>
      <div className="auth-art">
        <Braces size={72} />
        <h2>
          Practice.
          <br />
          Understand.
          <br />
          Build.
        </h2>
        <p>A practical field guide to writing X++.</p>
      </div>
    </div>
  );
}
function RecoveryPage({ reset = false }: { reset?: boolean }) {
  const capabilities = useLoad(
    () => api<{ passwordRecovery: boolean }>("/auth/capabilities"),
    [],
  );
  const [email, setEmail] = useState(""),
    [password, setPassword] = useState(""),
    [busy, setBusy] = useState(false),
    [error, setError] = useState(""),
    [message, setMessage] = useState("");
  const fragment = new URLSearchParams(location.hash.slice(1));
  const userId = fragment.get("user"),
    token = fragment.get("token");
  const ready = reset
    ? Boolean(userId && token)
    : capabilities.data?.passwordRecovery === true;
  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setError("");
    setMessage("");
    setBusy(true);
    try {
      if (reset) {
        await api("/auth/reset-password", "POST", { userId, token, password });
        setMessage("Password reset. You can now sign in.");
        setPassword("");
        history.replaceState(null, "", location.pathname);
      } else {
        const response = await api<{ message: string }>(
          "/auth/forgot-password",
          "POST",
          { email },
        );
        setMessage(response.message);
      }
    } catch (e) {
      setError((e as Error).message);
    } finally {
      setBusy(false);
    }
  }
  return (
    <div className="page narrow">
      <PageHeading
        title={reset ? "Choose a new password" : "Reset your password"}
        description={
          reset
            ? "Use a strong new password for your account."
            : "Enter your account email to request a reset link."
        }
      />
      {!reset && <Loading {...capabilities} />}
      {!ready && !message && !capabilities.loading && (
        <div className="notice">
          {reset
            ? "This reset link is incomplete or invalid."
            : "Email recovery is not configured on this server."}
        </div>
      )}
      {error && (
        <div className="notice error" role="alert">
          {error}
        </div>
      )}
      {message && (
        <div className="notice success" role="status">
          {message}
        </div>
      )}
      {ready && (!reset || !message) && (
        <form className="auth-form" onSubmit={submit}>
          {reset ? (
            <label>
              New password
              <input
                type="password"
                autoComplete="new-password"
                value={password}
                minLength={8}
                maxLength={128}
                required
                onChange={(e) => setPassword(e.target.value)}
              />
            </label>
          ) : (
            <label>
              Email address
              <input
                type="email"
                autoComplete="email"
                value={email}
                required
                onChange={(e) => setEmail(e.target.value)}
              />
            </label>
          )}
          <button className="primary" disabled={busy}>
            {busy
              ? "Please wait…"
              : reset
                ? "Reset password"
                : "Send reset link"}
          </button>
        </form>
      )}
      <Link className="button" to="/login">
        Back to sign in
      </Link>
    </div>
  );
}
function SettingsPage() {
  const { user, setUser, preferences, updatePreferences } = useSession();
  const [error, setError] = useState(""),
    [message, setMessage] = useState("");
  const navigate = useNavigate();
  async function save(p: Partial<Preferences>) {
    setError("");
    try {
      await updatePreferences(p);
      setMessage("Preference saved.");
    } catch (e) {
      setError((e as Error).message);
    }
  }
  async function exportData() {
    try {
      const d = await api("/account/export", "POST");
      const url = URL.createObjectURL(
        new Blob([JSON.stringify(d, null, 2)], { type: "application/json" }),
      );
      const a = document.createElement("a");
      a.href = url;
      a.download = "xpplab-export.json";
      a.click();
      URL.revokeObjectURL(url);
    } catch (e) {
      setError((e as Error).message);
    }
  }
  return (
    <div className="page narrow">
      <PageHeading
        title="Settings"
        description="Make your workspace comfortable and manage your account."
      />
      <section className="settings-section">
        <h2>Appearance</h2>
        <div className="settings-row">
          <div>
            <strong>Theme</strong>
            <p>Choose your preferred interface and editor theme.</p>
          </div>
          <ThemeControl />
        </div>
        <div className="settings-row">
          <label>
            Editor font size{" "}
            <select
              value={preferences.editorFontSize}
              onChange={(e) => void save({ editorFontSize: +e.target.value })}
            >
              {[12, 13, 14, 15, 16, 17, 18, 19, 20, 22, 24].map((n) => (
                <option key={n}>{n}</option>
              ))}
            </select>
          </label>
        </div>
        <div className="settings-row">
          <label className="row">
            <input
              type="checkbox"
              checked={preferences.reducedMotion}
              onChange={(e) => void save({ reducedMotion: e.target.checked })}
            />{" "}
            Reduce motion
          </label>
        </div>
      </section>
      <section className="settings-section">
        <h2>Account</h2>
        {user ? (
          <>
            <p>
              {user.displayName} · {user.email}
            </p>
            <button onClick={() => void exportData()}>
              Export account data
            </button>
            <div className="danger-zone">
              <strong>Delete account</strong>
              <p>Permanently delete your account and its learning history.</p>
              <button
                className="danger"
                onClick={async () => {
                  if (
                    !confirm(
                      "Permanently delete your account and learning history?",
                    )
                  )
                    return;
                  try {
                    await api("/account", "DELETE");
                    clearToken();
                    setUser(null);
                    navigate("/register");
                  } catch (e) {
                    setError((e as Error).message);
                  }
                }}
              >
                Delete account
              </button>
            </div>
          </>
        ) : (
          <RequireSignIn />
        )}
      </section>
      {message && <p role="status">{message}</p>}
      {error && (
        <p className="error" role="alert">
          {error}
        </p>
      )}
    </div>
  );
}
createRoot(document.getElementById("root")!).render(
  <BrowserRouter>
    <SessionProvider>
      <Shell />
    </SessionProvider>
  </BrowserRouter>,
);
