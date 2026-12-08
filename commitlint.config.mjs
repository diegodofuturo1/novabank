// Conventional Commits: https://www.conventionalcommits.org
// Escopos sugeridos: accounts, transfers, statement, fraud, notifications, gateway,
// web, infra, k8s, ci, docs, deps
export default {
  extends: ['@commitlint/config-conventional'],
  rules: {
    'subject-case': [0],
    'body-max-line-length': [1, 'always', 120],
  },
};
