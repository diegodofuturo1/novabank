// Conventional Commits: https://www.conventionalcommits.org
// Escopos sugeridos: accounts, transfers, statement, fraud, notifications, gateway,
// web, infra, k8s, ci, docs, deps
export default {
  extends: ['@commitlint/config-conventional'],
  rules: {
    'subject-case': [0],
    'body-max-line-length': [1, 'always', 120],
  },
  // Commits do Dependabot já seguem o padrão (build(deps): ..., ci(deps): ...), mas o corpo e o rodapé trazem
  // linhas longas geradas (links, metadados YAML) que reprovariam nas regras de tamanho. Fase 6.3.
  ignores: [(message) => message.includes('Signed-off-by: dependabot[bot]')],
};
