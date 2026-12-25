/** Reusable, deterministic exercise factories. */
export const declTask = (type, name, value, altName, altValue) => ({
  kind: 'code',
  guided: {
    starter: `// Declare ${type} ${name} with value ${value} and print it\n`,
    solution: `${type} ${name} = ${value};\ninfo(${name});`, vars: [name]
  },
  independent: {
    starter: `// Declare ${type} ${altName ?? name} with value ${altValue ?? value} and print it\n`,
    solution: `${type} ${altName ?? name} = ${altValue ?? value};\ninfo(${altName ?? name});`,
    vars: [altName ?? name]
  }
});

export const exprTask = (decls, resultType, resultName, expr, altExpr = expr) => {
  const prefix = decls.join('\n');
  return {
    kind: 'code',
    guided: {
      starter: `${prefix}\n// Compute ${resultName}\n`,
      solution: `${prefix}\n${resultType} ${resultName} = ${expr};\ninfo(${resultName});`,
      vars: [resultName]
    },
    independent: {
      starter: `${prefix}\n// Compute ${resultName}\n`,
      solution: `${prefix}\n${resultType} ${resultName} = ${altExpr};\ninfo(${resultName});`,
      vars: [resultName]
    }
  };
};

export const directTask = (solution, starter = '// Write your solution here\n', vars = [], altSolution = solution) => ({
  kind: 'code',
  guided: { starter, solution, vars },
  independent: { starter: '// Write your solution here\n', solution: altSolution, vars }
});

export const designTask = (question, options, answer, fillPrompt, fillAnswer, steps, order, hints) => ({
  kind: 'design', question, options, answer, fillPrompt, fillAnswer, steps, order, hints
});

