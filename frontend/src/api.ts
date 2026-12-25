export type Theme = "light" | "dark" | "system";
export type User = { userId: string; email: string; displayName: string };
export type Preferences = {
  theme: Theme;
  editorFontSize: number;
  reducedMotion: boolean;
};
export type Module = {
  id: string;
  slug: string;
  title: string;
  description: string;
  order: number;
  lessonCount: number;
  objectives: string[];
  prerequisiteIds: string[];
};
export type LessonSummary = {
  id: string;
  slug: string;
  title: string;
  order: number;
  objective: string;
  estimatedMinutes: number;
  compatibility: string;
};
export type ModuleDetail = Module & { lessons: LessonSummary[] };
export type ExerciseSummary = {
  id: string;
  slug: string;
  type: string;
  difficulty: string;
  order: number;
  isIndependent: boolean;
  isMandatory?: boolean;
  lessonId?: string;
  lessonTitle?: string;
  moduleSlug?: string;
  prompt?: string;
};
export type Lesson = LessonSummary & {
  moduleSlug: string;
  theoryMarkdown: string;
  exampleCode: string;
  skills: string[];
  prerequisites: string[];
  exercises: ExerciseSummary[];
};
export type Exercise = ExerciseSummary & {
  prompt: string;
  starterCode: string;
  options: string[];
  hintCount: number;
  skills: string[];
  isChallenge: boolean;
};
export type Diagnostic = {
  severity: string | number;
  code: string;
  message: string;
  line?: number;
  column?: number;
  span?: { line: number; column: number };
};
export type Trace = {
  step: number;
  line: number;
  column: number;
  kind: string;
  statement: string;
  variables: Record<string, string>;
  outputDelta: string[];
};
export type Execution = {
  status: string;
  output: string[];
  diagnostics: Diagnostic[];
  trace?: Trace[];
  steps: number;
  durationMs: number;
};
export type Grade = {
  passed: boolean;
  attemptId: string;
  publicResults: {
    passed: boolean;
    message: string;
    expected?: string;
    actual?: string;
  }[];
  diagnostics: Diagnostic[];
};
export type Progress = {
  lessons: {
    lessonId: string;
    status: string;
    completed: boolean;
    lastVisitedAt: string;
  }[];
  skills: {
    skillId: string;
    skillSlug: string;
    score: number;
    independentPasses: number;
    nextReviewAt?: string;
  }[];
  dueReviews: { id: string; exerciseSlug: string; dueAt: string }[];
  passedExerciseIds: string[];
  recentAttempts: {
    exerciseId: string;
    passed: boolean;
    createdAt: string;
    hintsUsed: number;
  }[];
};
export type Skill = { id: string; slug: string; title: string };
export type Reference = {
  id: string;
  title: string;
  category: string;
  syntax: string;
  description: string;
  supported: boolean;
  notes: string;
};
export type Dataset = { id: string; version: string; fixtureJson: string };
export type Milestone = {
  id: string;
  order: number;
  title: string;
  description: string;
};
export type Project = {
  id: string;
  slug: string;
  title: string;
  description: string;
  difficulty: string;
  milestoneCount: number;
  milestones?: Milestone[];
  rubric?: string[];
};
export class ApiError extends Error {
  constructor(
    public status: number,
    message: string,
  ) {
    super(message);
  }
}
let token: string | null = null;
export function clearToken() {
  token = null;
}
async function csrf() {
  if (token) return token;
  const r = await fetch("/api/v1/auth/antiforgery", {
    credentials: "same-origin",
    cache: "no-store",
  });
  if (!r.ok) throw new ApiError(r.status, "Unable to verify your session.");
  token = (await r.json()).token;
  return token;
}
export async function api<T>(
  path: string,
  method = "GET",
  body?: unknown,
): Promise<T> {
  const mutation = method !== "GET";
  const headers: Record<string, string> = {};
  if (body !== undefined) headers["Content-Type"] = "application/json";
  if (mutation) headers["X-CSRF-TOKEN"] = (await csrf()) ?? "";
  const r = await fetch("/api/v1" + path, {
    method,
    headers,
    credentials: "same-origin",
    body: body === undefined ? undefined : JSON.stringify(body),
  });
  if (!r.ok) {
    if (r.status === 401) clearToken();
    const d = await r.json().catch(() => ({}));
    throw new ApiError(
      r.status,
      d.detail || d.error || d.title || `Request failed (${r.status}).`,
    );
  }
  return r.status === 204 ? (undefined as T) : await r.json();
}
export const emptyProgress: Progress = {
  lessons: [],
  skills: [],
  dueReviews: [],
  passedExerciseIds: [],
  recentAttempts: [],
};
export const titleCase = (s: string) =>
  s.replace(/-/g, " ").replace(/\b\w/g, (c) => c.toUpperCase());
