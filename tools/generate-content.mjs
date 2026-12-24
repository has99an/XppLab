#!/usr/bin/env node
/**
 * Reproducible XppLab content generator (version 1.0.0).
 * Emits a draft to backend/XppLab.Infrastructure/Seed/Data/content.draft.json.
 * tools/XppLab.ContentTool then computes prediction answers from XppRunner,
 * derives expected outputs/final variables from reference solutions, and
 * validates every solution with the deterministic Grader before writing content.json.
 */
import { writeFileSync, mkdirSync } from 'node:fs';
import { dirname, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { ContentBuilder, modules, skills, standardExercises } from './content/core.mjs';
import { modules01to04 } from './content/module-01-04.mjs';
import { modules05to08 } from './content/module-05-08.mjs';
import { modules09to12 } from './content/module-09-12.mjs';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const dataDir = resolve(root, 'backend/XppLab.Infrastructure/Seed/Data');
mkdirSync(dataDir, { recursive: true });

const catalogs = { ...modules01to04, ...modules05to08, ...modules09to12 };
const builder = new ContentBuilder();

for (const module of modules) {
  const rows = catalogs[module.slug];
  if (!rows || rows.length === 0) throw new Error('Missing catalog for ' + module.slug);
  rows.forEach(([slug, title, objective, theory, example, task], index) => {
    const previous = index > 0 ? [`${module.slug}/${rows[index - 1][0]}`] : [];
    builder.addLesson(module.slug, index + 1, {
      slug, title, objective, theory, example, task,
      skills: skills.filter(s => s.module === module.slug).map(s => s.slug),
      prerequisites: index < 2 ? [] : previous,
      compatibility: task.kind === 'design' ? 'design-reading' : 'supported',
      minutes: 6 + (index % 5)
    }, standardExercises);
  });
}

const projects = [
  {
    slug: 'credit-limit-gate', title: 'Credit limit gate', order: 1, difficulty: 'beginner',
    description: 'Build a deterministic credit check over the fictional USMF customer fixture using select, validation and a clear decision.',
    rubric: ['Selects the correct customer', 'Applies inclusive boundary rule', 'Prints the exact decision label'],
    milestones: [
      { order: 1, title: 'Select the customer', description: 'Select account 1003 and print its CreditMax.',
        acceptance: { inputJson: '{}', assertionJson: { output: ['2500'] } } },
      { order: 2, title: 'Apply the gate', description: 'For an order of 2000.00, print "Approved" when it fits within CreditMax.',
        acceptance: { inputJson: '{}', assertionJson: { output: ['Approved'] } } },
      { order: 3, title: 'Guard zero credit', description: 'For account 1004, print "Blocked" because CreditMax is zero.',
        acceptance: { inputJson: '{}', assertionJson: { output: ['Blocked'] } } }
    ]
  },
  {
    slug: 'sales-order-total', title: 'Sales order total', order: 2, difficulty: 'intermediate',
    description: 'Compute order totals from SalesLine rows and classify them against a threshold.',
    rubric: ['Filters by SalesId', 'Accumulates quantity times price in real', 'Applies threshold consistently'],
    milestones: [
      { order: 1, title: 'Line amount', description: 'Print the amount of line 1 on SO-1001.',
        acceptance: { inputJson: '{}', assertionJson: { output: ['251'] } } },
      { order: 2, title: 'Order total', description: 'Sum all lines of SO-1001 and print the total.',
        acceptance: { inputJson: '{}', assertionJson: { output: ['451'] } } },
      { order: 3, title: 'Threshold decision', description: 'Print "Free shipping" when SO-1001 total >= 200.00.',
        acceptance: { inputJson: '{}', assertionJson: { output: ['Free shipping'] } } }
    ]
  },
  {
    slug: 'company-reconciliation', title: 'Company reconciliation', order: 3, difficulty: 'intermediate',
    description: 'Compare totals across two companies without leaking rows across DataAreaId boundaries.',
    rubric: ['Uses changeCompany explicitly', 'Sums within active company only', 'Compares expected and actual totals'],
    milestones: [
      { order: 1, title: 'USMF total', description: 'Sum CreditMax of USMF customers and print the total.',
        acceptance: { inputJson: '{}', assertionJson: { output: ['20050'] } } },
      { order: 2, title: 'CEEU total', description: 'Switch to CEEU and sum CreditMax of its customers.',
        acceptance: { inputJson: '{}', assertionJson: { output: ['24000'] } } },
      { order: 3, title: 'Isolation check', description: 'In USMF, search for account 2001 and print the empty result.',
        acceptance: { inputJson: '{}', assertionJson: { output: [''] } } }
    ]
  },
  {
    slug: 'transactional-order-hold', title: 'Transactional order hold', order: 4, difficulty: 'advanced',
    description: 'Use a buffer transaction and rollback to keep credit state consistent.',
    rubric: ['Uses ttsBegin/ttsCommit or ttsAbort', 'Inserts a complete customer row', 'Verifies post-transaction state'],
    milestones: [
      { order: 1, title: 'Commit a hold', description: 'Insert account 9900 with CreditMax 0.00 inside ttsBegin/ttsCommit, then print its CreditMax.',
        acceptance: { inputJson: '{}', assertionJson: { output: ['0'] } } },
      { order: 2, title: 'Roll back a hold', description: 'Insert account 9901 inside ttsBegin, abort, then print its AccountNum (empty).',
        acceptance: { inputJson: '{}', assertionJson: { output: [''] } } }
    ]
  }
];

const reference = [
  ['int', 'Types', 'int count = 10;', '32-bit integer with checked arithmetic.', true, 'Supported exactly; overflow emits XPP_OVERFLOW.'],
  ['int64', 'Types', 'int64 total = 5000000000L;', '64-bit integer; literals use the L suffix.', true, 'Display includes trailing L.'],
  ['real', 'Types', 'real price = 12.50;', 'Decimal monetary value.', true, 'Decimal arithmetic preserves scale.'],
  ['str', 'Types', 'str name = "Contoso";', 'Text literal in single or double quotes.', true, 'Comparisons are case-insensitive.'],
  ['boolean', 'Types', 'boolean active = true;', 'Truth value.', true, ''],
  ['void', 'Types', 'static void log() {}', 'No return value.', true, ''],
  ['container', 'Types', 'container c = ["A", 1];', 'Ordered heterogeneous tuple.', true, '1-based indexing; conPeek/conLen/conIns/conDel.'],
  ['mod', 'Operators', 'int r = 17 mod 5;', 'Integer remainder keyword.', true, 'Not the % symbol.'],
  ['assignment', 'Operators', 'count += 3;', 'Assignment and compound assignment.', true, '= += -= *= /= ++ --'],
  ['relational', 'Operators', 'if (a <= b) {}', 'Equality and ordering comparisons.', true, 'String comparisons are case-insensitive.'],
  ['short-circuit', 'Operators', 'd != 0 && n / d > 1', '&& and || evaluate left to right lazily.', true, ''],
  ['if-else', 'Control flow', 'if (x) {} else {}', 'Conditional branching.', true, 'else if chains supported.'],
  ['while', 'Control flow', 'while (i < 5) { i++; }', 'Condition-checked iteration.', true, 'break and continue supported.'],
  ['for', 'Control flow', 'for (int i = 1; i <= 5; i++) {}', 'Three-part iteration.', true, 'Loop variable scoped to the loop.'],
  ['static-method', 'Methods', 'static int f(int n) { return n; }', 'Named reusable procedure.', true, 'Recursion capped at depth 64.'],
  ['class', 'Classes', 'class C { int x; public void new(int v) { x = v; } }', 'Class with field and constructor.', true, 'Single inheritance with super() constructor calls; no virtual dispatch.'],
  ['this', 'Classes', 'this.x = v;', 'Reference to the current instance.', true, ''],
  ['extends', 'Classes', 'class D extends C {}', 'Base class inheritance.', true, 'Base fields copied; super(...) calls base constructor.'],
  ['info', 'Built-ins', 'info("Hello");', 'Emit an output line.', true, 'Writes to run output, capped at 64 KiB.'],
  ['int2Str', 'Built-ins', 'int2Str(42)', 'Convert int to string.', true, ''],
  ['int642Str', 'Built-ins', 'int642Str(42L)', 'Convert int64 to string.', true, ''],
  ['real2Str', 'Built-ins', 'real2Str(12.50)', 'Convert real to string.', true, ''],
  ['num2Str', 'Built-ins', 'num2Str(12.5, 2)', 'Format a real to fixed decimals.', true, ''],
  ['str2Int', 'Built-ins', 'str2Int("42")', 'Parse integer from string.', true, 'Invalid text raises XPP_CONVERSION.'],
  ['str2Int64', 'Built-ins', 'str2Int64("42")', 'Parse int64 from string.', true, ''],
  ['any2Str', 'Built-ins', 'any2Str(x)', 'Convert a supported value to string.', true, ''],
  ['strFmt', 'Built-ins', 'strFmt("SO %1", id)', 'Format with %1..%9 placeholders.', true, ''],
  ['strLen', 'Built-ins', 'strLen("ABC")', 'String length.', true, ''],
  ['subStr', 'Built-ins', 'subStr("Dynamics", 1, 3)', '1-based substring.', true, ''],
  ['strReplace', 'Built-ins', 'strReplace(s, "a", "b")', 'Case-insensitive replacement.', true, ''],
  ['abs-min-max', 'Built-ins', 'min(a, b)', 'Numeric extrema and magnitude.', true, ''],
  ['conPeek-conLen', 'Containers', 'conPeek(c, 2)', 'Read or measure a container.', true, '1-based indexing.'],
  ['conIns-conDel', 'Containers', 'conIns(c, 2, "B")', 'Insert or delete container elements.', true, 'Returns a new container.'],
  ['List', 'Collections', 'List l = new List(Types::Integer);', 'Ordered mutable list.', true, '0-based indexing; addEnd/addStart/removeEnd/removeStart/count/empty.'],
  ['Map', 'Collections', 'Map m = new Map(Types::String, Types::Integer);', 'Key-value map.', true, 'insert/lookup/exists/remove/count/empty.'],
  ['Set', 'Collections', 'Set s = new Set(Types::String);', 'Unique value set.', true, 'add/remove/exists/count/empty.'],
  ['select', 'Database', 'select cust where cust.CustGroup == "10";', 'Bind first matching fixture row.', true, 'firstOnly, order by asc/desc supported.'],
  ['while-select', 'Database', 'while select cust { info(cust.AccountNum); }', 'Iterate matching fixture rows.', true, 'Scoped to active company.'],
  ['join', 'Database', 'while select cust join sales where ...', 'Inner, exists and notExists joins.', true, 'Joined fields prefixed by table name.'],
  ['changeCompany', 'Database', 'changeCompany("CEEU");', 'Switch active company.', true, 'USMF and CEEU fixtures.'],
  ['curCompany', 'Database', 'info(curCompany());', 'Read active company.', true, ''],
  ['crud', 'Database', 'cust.insert(); cust.update(); cust.delete();', 'Buffer writes on per-run fixture copy.', true, 'Never persisted between runs.'],
  ['ttsBegin', 'Transactions', 'ttsBegin(); ... ttsCommit();', 'Snapshot transaction boundaries.', true, 'ttsAbort restores the snapshot.'],
  ['CustTable', 'Sandbox tables', 'CustTable cust;', 'AccountNum, CustGroup, CreditMax, DataAreaId.', true, 'Fictional USMF/CEEU rows.'],
  ['SalesTable', 'Sandbox tables', 'SalesTable sales;', 'SalesId, CustAccount, SalesStatus, DataAreaId.', true, 'Duplicate keys for join practice.'],
  ['SalesLine', 'Sandbox tables', 'SalesLine line;', 'SalesId, LineNum, ItemId, SalesQty, SalesPrice, DataAreaId.', true, ''],
  ['InventTable', 'Sandbox tables', 'InventTable item;', 'ItemId, ItemName, DataAreaId.', true, ''],
  ['switch-try-catch', 'Unsupported', 'switch (x) { case 1: ... }', 'Switch and exception handling.', false, 'Design/reading exercises only; not executable.'],
  ['CLR-interop', 'Unsupported', 'System.IO.File.ReadAllText(...)', 'CLR or .NET library calls.', false, 'Blocked by allowlist; no filesystem or network access.'],
  ['forms-reports', 'Unsupported', 'FormRun / ReportRun APIs', 'AOT forms and reports runtime.', false, 'Design/reading exercises only.'],
  ['queries-coc-events', 'Unsupported', 'Query / QueryRun / CoC / eventHandler', 'Advanced F&O frameworks.', false, 'Design/reading exercises only.'],
  ['aggregates', 'Unsupported', 'sum(...) / group by / having', 'SQL aggregate select clauses.', false, 'Use explicit accumulator loops instead.'],
  ['arrays-anytype', 'Unsupported', 'int[] arr; anytype x;', 'Arrays, anytype, date, enums, delegates.', false, 'Not part of the educational subset.']
].map(([slug, category, syntax, description, supported, notes], order) =>
  ({ slug, category, title: slug, syntax, description, supported, notes, order }));

const draft = {
  version: '1.0.0',
  modules,
  skills,
  lessons: builder.lessons,
  exercises: builder.exercises,
  projects,
  reference
};

writeFileSync(resolve(dataDir, 'content.draft.json'), JSON.stringify(draft, null, 2));
console.log(`Draft: ${modules.length} modules, ${skills.length} skills, ${builder.lessons.length} lessons, ${builder.exercises.length} exercises, ${projects.length} projects, ${reference.length} reference entries.`);
