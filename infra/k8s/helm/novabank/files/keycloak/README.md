# Keycloak: realm `novabank` como código

`novabank-realm.json` é importado automaticamente na **primeira** subida do Keycloak (`start-dev --import-realm`), tanto no
docker compose (`infra/docker`) quanto no Kubernetes (o chart lê o arquivo daqui e monta num ConfigMap). Por isso ele mora
dentro do chart: o Helm só enxerga arquivos da pasta do próprio chart.
Se o realm já existe, a importação é ignorada: o banco do Keycloak é a fonte da verdade a partir daí.

## O que o realm define

| Item                   | Valor                                                                                    |
| ---------------------- | ---------------------------------------------------------------------------------------- |
| Client `novabank-web`  | SPA, **público** (sem segredo), Authorization Code + **PKCE S256**, sem password grant   |
| Client `novabank-api`  | Só representa a API: é a audiência (`aud`) exigida pelos serviços                        |
| Papéis                 | `customer` (cliente) e `admin` (backoffice)                                              |
| Claims extras no token | `roles` (lista de papéis), `cpf` (atributo do usuário), `aud: novabank-api`              |
| Atributo `cpf`         | Validado (11 dígitos); o usuário **vê**, mas só o admin **edita** (ver ADR 0006)         |
| Tokens                 | access token de 5 min; refresh token rotativo (cada um vale uma vez)                     |
| Proteções              | bloqueio por força bruta (5 tentativas), política de senha forte, `sslRequired=external` |

## Usuários de desenvolvimento

Senha de todos: `Senha@123` (apenas ambiente local).

| Usuário | Papéis          | CPF            |
| ------- | --------------- | -------------- |
| `ana`   | customer        | 529.982.247-25 |
| `bruno` | customer        | 111.444.777-35 |
| `carla` | customer, admin | 390.533.447-05 |

Console de administração: http://localhost:8080/admin no compose (usuário/senha em `infra/docker/.env`) ou
http://auth.novabank.localhost/admin no cluster (`credentials` em `infra/k8s/helm/novabank/values.yaml`).

## Alterei o JSON: como reimportar?

1. No console de administração, apague o realm `novabank` (Realm settings → Action → Delete).
2. `docker compose -f infra/docker/docker-compose.infra.yml --env-file infra/docker/.env restart keycloak`

O realm é recriado a partir do arquivo. Para começar tudo do zero (todos os bancos): `npm run infra:reset && npm run infra:up`.

No Kubernetes, o `helm upgrade` com o JSON alterado já recria o pod do Keycloak (o hash do arquivo está no pod), mas a
importação continua ignorando um realm existente: apague o realm no console antes, ou recrie o cluster (`npm run k8s:down`).

## Editando o JSON

O arquivo é a fonte da verdade e pode ser editado à mão. Atenção a `components → kc.user.profile.config`:
é um JSON **dentro de uma string** (a configuração do user profile), então aspas precisam de escape.
