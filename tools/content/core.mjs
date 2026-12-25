/** Shared generators and deterministic exercise factories for XppLab content. */

export const modules = [
  { slug: 'foundations', title: 'Foundations', order: 1, description: 'Variables, types, arithmetic, conversions and diagnostics.', prerequisiteIds: [],
    objectives: ['Declare and initialize X++ variables', 'Evaluate expressions with correct precedence', 'Convert between numeric and string types', 'Read diagnostics with line/column precision'] },
  { slug: 'control-flow', title: 'Control Flow', order: 2, description: 'Comparisons, logical operators and branching decisions.', prerequisiteIds: ['foundations'],
    objectives: ['Compare values with relational operators', 'Combine conditions with short-circuit logic', 'Structure nested decisions clearly'] },
  { slug: 'loops', title: 'Loops', order: 3, description: 'Iteration, counters, accumulators and safe termination.', prerequisiteIds: ['foundations', 'control-flow'],
    objectives: ['Write while and for loops', 'Accumulate totals across iterations', 'Control loops with break and continue', 'Reason about off-by-one errors'] },
  { slug: 'methods', title: 'Methods', order: 4, description: 'Parameters, return values, validation and decomposition.', prerequisiteIds: ['control-flow', 'loops'],
    objectives: ['Declare static methods with parameters and returns', 'Validate inputs inside methods', 'Decompose business calculations'] },
  { slug: 'oop', title: 'Object-Oriented X++', order: 5, description: 'Classes, fields, constructors, encapsulation and inheritance.', prerequisiteIds: ['methods'],
    objectives: ['Model entities with classes and fields', 'Initialize objects through constructors', 'Use inheritance and super() where supported'] },
  { slug: 'collections', title: 'Collections', order: 6, description: 'Containers, List, Map and Set for in-memory aggregation.', prerequisiteIds: ['methods', 'loops'],
    objectives: ['Build and read containers', 'Use List, Map and Set within the supported subset', 'Aggregate and deduplicate data'] },
  { slug: 'database', title: 'Database Programming', order: 7, description: 'Table buffers, select, joins, company scope and transactions.', prerequisiteIds: ['loops', 'collections'],
    objectives: ['Read fictional table buffers with select', 'Filter, order and join constrained datasets', 'Respect company scoping', 'Use snapshot transactions'] },
  { slug: 'business-logic', title: 'Business Logic', order: 8, description: 'Validation, monetary calculations, state transitions and error handling.', prerequisiteIds: ['database', 'methods'],
    objectives: ['Validate customer and order rules', 'Compute line totals and discounts deterministically', 'Separate validation from calculation'] },
  { slug: 'fo-development', title: 'F&O Development', order: 9, description: 'AOT, models, packages, tables, EDTs, enums, forms and data entities (design and reading).', prerequisiteIds: ['database'],
    objectives: ['Explain AOT object roles', 'Choose appropriate table properties and relations', 'Distinguish forms from data entities'] },
  { slug: 'advanced-xpp', title: 'Advanced X++', order: 10, description: 'CoC, event handlers, delegates, SysOperation and batch (design and reading).', prerequisiteIds: ['fo-development', 'oop'],
    objectives: ['Explain Chain of Command and next semantics', 'Recognize event handler patterns', 'Describe batch and SysOperation structure'] },
  { slug: 'professional-practice', title: 'Professional Practice', order: 11, description: 'Debugging, review, refactoring, security, performance and delivery.', prerequisiteIds: ['methods', 'database'],
    objectives: ['Interpret execution traces and diagnostics', 'Review code for security and performance risks', 'Structure testable changes'] },
  { slug: 'capstones', title: 'Capstones', order: 12, description: 'Integrated credit, sales, inventory and batch design challenges.', prerequisiteIds: ['business-logic', 'fo-development'],
    objectives: ['Combine validation, loops, methods and sandbox queries', 'Meet multi-milestone acceptance criteria', 'Explain design trade-offs'] }
];

export const skillsByModule = {
  foundations: ['types-and-declarations', 'arithmetic-and-precedence', 'conversions-and-io'],
  'control-flow': ['comparisons', 'logical-operators', 'branching'],
  loops: ['while-loops', 'for-loops', 'accumulators-and-control'],
  methods: ['parameters-and-returns', 'validation', 'decomposition'],
  oop: ['classes-and-fields', 'constructors', 'inheritance-and-this'],
  collections: ['containers', 'list-and-set', 'map-and-lookup'],
  database: ['table-buffers', 'select-and-order', 'joins-and-company', 'transactions'],
  'business-logic': ['validation-rules', 'monetary-calculations', 'state-transitions'],
  'fo-development': ['aot-objects', 'tables-and-edts', 'forms-and-entities'],
  'advanced-xpp': ['coc-and-events', 'batch-and-sysoperation', 'query-performance'],
  'professional-practice': ['debugging-and-traces', 'code-review', 'testing-and-refactoring'],
  capstones: ['integrated-validation', 'order-processing', 'reconciliation']
};

export const skills = modules.flatMap(m => skillsByModule[m.slug].map(s => ({
  slug: s, title: s.replace(/-/g, ' ').replace(/\b\w/g, c => c.toUpperCase()), module: m.slug
})));

const derive = (vars = []) => ({ _deriveOutput: true, _deriveVars: vars });
const hintsFor = (title, solution) => [
  `Restate the objective for '${title}' in one sentence.`,
  'Identify the required type(s), starting values and the exact name of the output.',
  'Check the lesson example for the supported X++ syntax and statement order.',
  'Sketch the algorithm in short pseudocode before opening the editor.',
  `Partial structure: ${solution.split('\n')[0].slice(0, 70)}`,
  `Reference solution:\n\`\`\`xpp\n${solution}\n\`\`\``
];

export class ContentBuilder {
  constructor() { this.lessons = []; this.exercises = []; }
  addLesson(module, order, spec, exerciseSpecs) {
    const key = `${module}/${spec.slug}`;
    this.lessons.push({
      module, slug: spec.slug, order, title: spec.title, objective: spec.objective,
      estimatedMinutes: spec.minutes ?? 8, prerequisites: spec.prerequisites ?? [],
      skills: spec.skills, theoryMarkdown: spec.theory, exampleCode: spec.example,
      compatibility: spec.compatibility ?? 'supported'
    });
    for (const [index, ex] of exerciseSpecs(this, key, spec).entries()) this.exercises.push({ ...ex, order: index + 1 });
    return key;
  }
  code({ lesson, slug, type = 'code', difficulty = 'beginner', prompt, starter, solution,
    skills, independent = true, challenge = false, mandatory = true, vars = [], hidden = [], title = '' }) {
    const testCases = [{
      visibility: 'public', inputJson: '{}', assertionJson: JSON.stringify(derive(vars)), order: 1
    }];
    hidden.forEach((h, i) => testCases.push({
      visibility: 'hidden', inputJson: h.inputJson ?? '{}',
      assertionJson: JSON.stringify(derive(h.vars ?? [])), order: i + 2
    }));
    return {
      lesson, slug, type, difficulty, order: this.exercises.filter(e => e.lesson === lesson).length + 1,
      prompt, starterCode: starter, solutionCode: solution, answer: '',
      skills, isIndependent: independent, isChallenge: challenge, isMandatory: mandatory,
      hints: hintsFor(title || slug, solution), testCases, configJson: '{}'
    };
  }
  predict({ lesson, slug, example, skills, difficulty = 'beginner', mandatory = false }) {
    return {
      lesson, slug, type: 'predict', difficulty, order: this.exercises.filter(e => e.lesson === lesson).length + 1,
      prompt: `Predict the exact output of this program (one line per info statement):\n\n\`\`\`xpp\n${example}\n\`\`\``,
      starterCode: '', solutionCode: '', answer: '', skills,
      isIndependent: true, isChallenge: false, isMandatory: mandatory,
      hints: ['Read the program top to bottom.', 'Substitute the literal values into each expression.',
        'Check operator precedence and control flow.', 'Track every variable change in a table.',
        'Verify the exact text passed to info().', 'Run the example in the playground to compare.'],
      testCases: [{ visibility: 'public', inputJson: '{}', assertionJson: JSON.stringify({ answer: '' }), order: 1 }],
      configJson: '{}'
    };
  }
  answerType({ lesson, slug, type, prompt, answer, assertion, skills, difficulty = 'beginner',
    independent = true, challenge = false, mandatory = true, hints, options = [] }) {
    return {
      lesson, slug, type, difficulty, order: this.exercises.filter(e => e.lesson === lesson).length + 1,
      prompt, starterCode: '', solutionCode: '', answer, skills,
      isIndependent: independent, isChallenge: challenge, isMandatory: mandatory,
      hints: hints ?? [
        'Eliminate answers that contradict the stated definition.',
        'Recall the exact semantics from the lesson theory.',
        'Check the wording for qualifiers such as "always" or "only".',
        'Compare the remaining options against the example.',
        'Focus on the specific mechanism asked about.',
        `The correct response is: ${answer}`
      ],
      testCases: [{ visibility: 'public', inputJson: '{}', assertionJson: JSON.stringify(assertion), order: 1 }],
      configJson: JSON.stringify({ options })
    };
  }
}

const orderOffset = (slug, count) => [...slug].reduce((n, c) => n + c.charCodeAt(0), 0) % count;

// Keep explicit input values named in an objective aligned with a variant's reference code.
// More complex variant semantics still require editorial review.
function variantObjective(objective, guided, independent) {
  const pattern = /"(?:[^"\\]|\\.)*"|'(?:[^'\\]|\\.)*'|\b\d+(?:\.\d+)?\b/g;
  const before = guided.match(pattern) ?? [];
  const after = independent.match(pattern) ?? [];
  if (before.length !== after.length) return objective;
  const replacements = new Map();
  for (let j = 0; j < before.length; j++) {
    if (before[j] === after[j]) continue;
    const a = before[j].replace(/^["']|["']$/g, "");
    const b = after[j].replace(/^["']|["']$/g, "");
    if (a && b && !replacements.has(a) && before.filter(v => v === before[j]).length === 1)
      replacements.set(a, b);
  }
  for (const [a, b] of replacements)
    objective = objective.replaceAll(new RegExp("(?<![A-Za-z0-9])" + a.replace(/[.*+?^${}()|[\]\\]/g, "\\$&") + "(?![A-Za-z0-9])", "g"), b);
  return objective;
}

/** Choose the right 3 exercises for a lesson and emit them. */
export function standardExercises(b, key, spec) {
  const task = spec.task;
  if (!task || (task.kind !== 'design' && !task.guided)) throw new Error('Invalid task for ' + key + ': ' + JSON.stringify(task));
  const skills = spec.skills;
  const out = [];
  if (task.kind === 'design') {
    const shift = 1 + orderOffset(spec.slug, task.steps.length - 1);
    const displayed = [...task.steps.slice(shift), ...task.steps.slice(0, shift)];
    const ordering = task.order.map(n => String((n - 1 - shift + task.steps.length) % task.steps.length + 1));
    out.push(b.answerType({ lesson: key, slug: `${spec.slug}-concept`, type: 'multiple-choice',
      prompt: task.question, answer: task.answer,
      assertion: { answer: task.answer }, options: [...task.options.slice(orderOffset(spec.slug, task.options.length)), ...task.options.slice(0, orderOffset(spec.slug, task.options.length))], skills, independent: false,
      hints: task.hints }));
    out.push(b.answerType({ lesson: key, slug: `${spec.slug}-fill`, type: 'fill',
      prompt: task.fillPrompt, answer: task.fillAnswer,
      assertion: { answer: task.fillAnswer }, skills,
      hints: ['Use the exact technical term from the lesson.', 'Check spelling and casing.',
        `The phrase contains ${task.fillAnswer.split(' ').length} word(s).`, 'Review the definition in the theory.',
        'Type the term precisely.', `Answer: ${task.fillAnswer}`] }));
    out.push(b.answerType({ lesson: key, slug: `${spec.slug}-order`, type: 'reorder',
      prompt: `Put these steps in the correct order for: ${spec.title}\n\n${displayed.map((s, i) => `${i + 1}. ${s}`).join('\n')}\n\nEnter the step numbers separated by '|' (for example 1|2|3).`,
      answer: ordering.join('|'),
      assertion: { orderedSequence: ordering }, skills, mandatory: false,
      hints: ['Find the first action that must happen.', 'Look for prerequisites between steps.',
        'Identify the final observable result.', 'Compare adjacent steps.',
        'Write the numbers in execution order.', `Order: ${ordering.join('|')}`] }));
    return out;
  }

  const g = task.guided, i = task.independent ?? task.guided;
  out.push(b.code({ lesson: key, slug: `${spec.slug}-guided`, prompt: task.guidedPrompt ?? spec.objective,
    starter: g.starter, solution: g.solution, skills, independent: false, vars: g.vars ?? [],
    hidden: g.hidden ?? [], title: spec.title }));
  out.push(b.code({ lesson: key, slug: `${spec.slug}-independent`,
    prompt: task.independentPrompt ?? `Independently solve: ${variantObjective(spec.objective, g.solution, i.solution)}`,
    starter: i.starter, solution: i.solution, skills, vars: i.vars ?? g.vars ?? [],
    hidden: i.hidden ?? [{ inputJson: JSON.stringify({ assertCode: '' }) }], title: spec.title }));
  if (spec.example) out.push(b.predict({ lesson: key, slug: `${spec.slug}-predict`, example: spec.example, skills }));
  return out;
}
