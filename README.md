# Desbravadores.Backend

[![Backend CI](https://github.com/LucasDevolps/Desbravadores.Backend/actions/workflows/backend-ci.yml/badge.svg)](https://github.com/LucasDevolps/Desbravadores.Backend/actions/workflows/backend-ci.yml)
[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4)](https://dotnet.microsoft.com/)

Backend (API HTTP) do projeto **Almirante**, que centraliza a gestão dos Desbravadores:
autenticação e gestão de usuários, senhas, eventos com cobranças por membro, lançamentos financeiros, dashboard,
notificações em tempo real, formação (classes e especialidades), almoxarifado e auditoria HTTP.

- **Stack:** .NET 10 / ASP.NET Core, SQL Server com Entity Framework Core, autenticação JWT Bearer.
- **Estado:** MVP funcional, com CI no GitHub Actions — detalhes em [Estado atual](#estado-atual).
- **Arquitetura:** diagramas C4 e decisões arquiteturais (ADRs) em [`docs/architecture`](docs/architecture/README.md).

## Estado atual

O backend está em fase de **MVP funcional** e possui:

- login com e-mail e senha e emissão de token JWT;
- cadastro, edição, exclusão lógica e listagem de usuários (CPF, RG/CIN, endereço consultado no ViaCEP, responsável, saúde e foto),
  com histórico por trigger;
- troca de senha própria e de terceiros por matriz de cargos, e recuperação assistida sem e-mail ([`docs/senhas.md`](docs/senhas.md));
- consulta dos dados do usuário autenticado e autoatendimento (dados pessoais, foto e eventos do próprio usuário);
- permissões por perfil (cadastros, financeiro, eventos, painel e autoatendimento) com hierarquia de cargos;
- acompanhamento de classes (regulares, avançadas e de liderança) e especialidades por membro, requisito por requisito,
  com revisões de requisitos, conclusão, investidura/entrega, registros históricos e relatórios;
- sessões persistidas, refresh rotativo e logout com revogação efetiva;
- criação, listagem, atualização e exclusão de lançamentos financeiros;
- registro e correção do pagamento efetivo (data e valor liquidados) de cada lançamento;
- dashboard administrativo com saldo realizado, entradas, saídas, desbravadores ativos e próximos eventos;
- resumo da Tesouraria com a série mensal de receitas e despesas realizadas dos últimos seis meses;
- notificações de débito e de evento por destinatário, com leitura individual e avisos em tempo real por SignalR;
- lançamento geral idempotente para todos os usuários, com autorização por cargo, filtros de
  período, resumo financeiro (provisório) e exclusão lógica auditada por trigger;
- paginação, busca e filtros na listagem de lançamentos;
- validação dos dados recebidos e respostas de erro no padrão Problem Details;
- migrações do banco executadas na inicialização;
- carga inicial idempotente de um administrador e de lançamentos demonstrativos;
- Swagger/OpenAPI com suporte a Bearer Token, ligado por padrão só em Development (`Swagger:Enabled` / `SWAGGER_ENABLED`);
- patrimônio e lista de desejos do almoxarifado ([`docs/almoxarifado.md`](docs/almoxarifado.md));
- acervo de documentos da Secretaria em Markdown, com criação idempotente, edição com versão e exclusão lógica auditada
  ([`docs/secretaria.md`](docs/secretaria.md));
- auditoria de toda chamada HTTP com sanitização e diário em disco ([`docs/auditoria-http.md`](docs/auditoria-http.md));
- health checks de prontidão e atividade;
- telemetria com OpenTelemetry por meio do Service Defaults do Aspire, exportada para o console do Aspire nos deploys;
- Nginx como reverse proxy no Docker Compose, com rate limit no login e encaminhamento do IP real do cliente;
- execução local com Docker Compose ou .NET Aspire;
- testes unitários, de componente e de integração com SQL Server real, cobertura de 100% de linhas e branches na medição
  combinada como gate do CI ([`docs/test-coverage.md`](docs/test-coverage.md)) e matriz de rastreabilidade
  ([`docs/rastreabilidade.md`](docs/rastreabilidade.md));
- integração contínua com GitHub Actions em runners hospedados e descartáveis.
- releases SemVer a partir de tags, com a imagem da API publicada no GHCR e rollback por digest.

## Tecnologias

- .NET 10;
- ASP.NET Core Web API;
- Entity Framework Core 10;
- SQL Server 2022;
- JWT Bearer;
- Swagger / OpenAPI;
- Nginx (reverse proxy e rate limit, no Docker Compose);
- .NET Aspire;
- OpenTelemetry;
- xUnit e WebApplicationFactory;
- Docker e Docker Compose;
- GitHub Actions.

## Estrutura do repositório

```text
.
├── .github/
│   ├── ISSUE_TEMPLATE/             # formulários de bug, feature, segurança e dívida técnica
│   ├── CODEOWNERS
│   ├── dependabot.yml              # atualizações semanais de NuGet, Actions e imagens Docker
│   ├── release.yml                 # categorias das release notes geradas pelo GitHub
│   ├── pull_request_template.md
│   └── workflows/
│       ├── backend-ci.yml          # restore, build e testes do backend
│       ├── codeql.yml              # análise estática CodeQL (C#)
│       ├── container-security.yml  # scan da imagem da API (Trivy) e SBOM CycloneDX
│       └── release.yml             # release: tag SemVer → imagem no GHCR + GitHub Release
├── src/
│   ├── Almirante.Api/              # API, regras, persistência e migrações
│   ├── Almirante.Api.Tests/        # testes unitários, de componente e de integração (SQL Server real)
│   ├── Almirante.AppHost/          # orquestração local com Aspire
│   ├── Almirante.ServiceDefaults/  # health checks, telemetria e service discovery
│   ├── coverage.runsettings        # coleta de cobertura (Coverlet)
│   ├── coverage-baseline*.json     # gates de cobertura combinada (100%) e unitária
│   └── Almirante.slnx
├── docs/                           # guias por módulo, segurança, cobertura, rastreabilidade, arquitetura (C4 e ADRs), SQL
├── nginx/
│   ├── nginx.conf                  # reverse proxy e rate limit do login (Docker Compose)
│   ├── https.conf                  # listener HTTPS local (compose.https.yaml)
│   ├── nginx.tls.conf              # ambiente publicado com certificado real (compose.tls.yaml)
│   └── nginx.windows.conf          # nginx nativo do deploy Windows/IIS
├── scripts/                        # bootstrap SQL, preflight do deploy, cobertura e seus testes (scripts/tests)
├── compose.yaml
├── compose.https.yaml              # overlay: HTTPS local com certificado autoassinado
├── compose.tls.yaml                # overlay: TLS publicado com certificado real
├── compose.release.yaml            # overlay: API a partir da imagem de uma release (GHCR)
├── .env.example
├── CONTRIBUTING.md
├── SECURITY.md
└── README.md
```

## Executar com Docker Compose

Passo a passo completo para uma máquina Ubuntu/Pop!_OS, da instalação do Docker ao backup:
[`docs/instalacao-ubuntu.md`](docs/instalacao-ubuntu.md).

### Pré-requisitos

- Docker com o comando `docker compose` disponível.

### Configuração

Na raiz do repositório, crie o arquivo de configuração local:

```bash
cp .env.example .env
```

Altere no `.env`, no mínimo, os valores de:

- `SQL_SA_PASSWORD` (só o SQL Server e o bootstrap a conhecem; a API nunca a recebe);
- `SQL_ADMIN_USER` e `SQL_ADMIN_PASSWORD` (identidade administrativa dedicada da API, obrigatórias, nunca `sa`; 16+ caracteres, diferente da senha do `sa`);
- `JWT_KEY_V1` (Base64 de no mínimo 32 bytes) e `JWT_ACTIVE_KEY_ID`;
- `SEED_ADMIN_SENHA` (política: 12–128 caracteres, não trivial; ver [`docs/authentication-security.md`](docs/authentication-security.md)).

Todo valor `DEFINA_...` do `.env.example` é um placeholder: a API recusa iniciar com a chave JWT placeholder e recusa criar o admin inicial com senha placeholder ou fraca. Gere a chave com `openssl rand -base64 32`. O arquivo `.env` contém segredos locais e não deve ser versionado.

Antes de iniciar com HTTPS local, prepare o [certificado TLS](docs/local-login.md).

### Inicialização

```bash
docker compose -f compose.yaml -f compose.https.yaml up --build
```

Com os valores do `.env.example`, os serviços ficam disponíveis em:

- API (HTTPS, obrigatório para autenticação): `https://localhost:8443`;
- API (HTTP): `http://localhost:8090`;
- Swagger: `http://localhost:8090/swagger` (só em Development ou com `SWAGGER_ENABLED=true`);
- readiness: `http://localhost:8090/health`;
- liveness: `http://localhost:8090/alive`;
- SQL Server: `localhost,14330`.

O arquivo `compose.https.yaml` habilita o TLS local. O Compose base continua disponível sem certificados para ambientes que configuram sua própria terminação TLS.

O Compose utiliza o volume nomeado `almirante-sqlserver-data` para persistir os dados do SQL Server.

Para encerrar os contêineres sem apagar os dados:

```bash
docker compose down
```

Para também remover o volume persistente:

```bash
docker compose down -v
```

## Arquitetura com Nginx (Docker Compose)

No Docker Compose, o Nginx atua como reverse proxy e único ponto de entrada HTTP externo:

```text
Cliente
  |
  v
Nginx (:8090 -> :80)
  |
  v
API (rede interna, :8080)
  |
  v
SQL Server
```

A API deixou de publicar porta diretamente no host (não existe mais `ports: 8090:8080` no serviço
`api`); ela só é alcançável pela rede interna do Compose (`almirante-net`), pelo nginx. Isso evita
que alguém acesse a API diretamente e contorne o rate limit do login. A porta externa continua
sendo `8090` (variável `API_HOST_PORT`), agora publicada pelo nginx.

### TLS num ambiente publicado (domínio/IP público real)

`compose.https.yaml` (acima) é só para desenvolvimento local, com certificado autoassinado. Para um
ambiente acessível fora da máquina local, use o overlay `compose.tls.yaml` com um certificado real
(emitido por uma CA, ex.: Let's Encrypt, ou fornecido pela infraestrutura do domínio):

```bash
# .env desse ambiente: NGINX_CONF_FILE=nginx.tls.conf, TLS_CERT_PATH, TLS_KEY_PATH, API_HOST_PORT=80
docker compose -f compose.yaml -f compose.tls.yaml up -d --build
```

`nginx/nginx.tls.conf` faz a porta 80 **somente** redirecionar (`308`) para HTTPS; o conteúdo é
servido apenas em 443, com o certificado apontado por `TLS_CERT_PATH`/`TLS_KEY_PATH` (fora do Git).
Detalhes, geração/validação do certificado e o que preencher no `.env` (inclusive para quem usa
Pop!_OS/Linux) estão em [`docs/authentication-security.md`](docs/authentication-security.md).

### Rate limit do login

`POST /api/Auth/login` (e variações de caixa equivalentes, como `/api/auth/login`) tem rate limit
aplicado pelo Nginx, configurado em `nginx/nginx.conf`:

- até **3 tentativas imediatas por IP** em uma janela de **60 segundos**, sem atraso artificial;
- a partir da 4ª tentativa na mesma janela, a resposta é `429 Too Many Requests`, com corpo:

  ```json
  {
    "title": "Muitas tentativas de login.",
    "status": 429,
    "detail": "Aguarde antes de tentar realizar o login novamente."
  }
  ```

  com `Content-Type: application/problem+json` e o header `Retry-After: 60` (só nessa resposta);
- passado o período de recuperação (~60s), novas tentativas voltam a ser permitidas;
- além do Nginx, a própria API limita o login por IP (padrão 5 tentativas/60 s, `429` com `Retry-After`) e bloqueia temporariamente a conta após falhas consecutivas de senha (padrão 10 em 15 min, bloqueio de 15 min) — ver [`docs/authentication-security.md`](docs/authentication-security.md);
- nenhum outro endpoint (`/api/Auth/Me`, `/api/Usuarios`, `/api/Lancamentos`, `/health`, `/alive`,
  Swagger etc.) é afetado por esse limite.

Para alterar o limite ou a janela, edite as diretivas `rate=` (na `limit_req_zone`) e `burst=` (no
`location` do login) em `nginx/nginx.conf` — os comentários no próprio arquivo explicam a relação
entre os dois valores.

### Encaminhamento do IP real e proteção contra spoofing

O Nginx encaminha para a API os headers `Host`, `X-Real-IP`, `X-Forwarded-For` e
`X-Forwarded-Proto`. A API usa `ForwardedHeadersMiddleware` (`app.UseForwardedHeaders()`, em
`Program.cs`, antes de `UseHttpsRedirection()` e de qualquer middleware de autenticação/autorização)
para traduzir esses headers, de forma que `HttpContext.Connection.RemoteIpAddress` passe a
representar o IP real do cliente — disponível para uso futuro em auditoria, bloqueio por IP etc.

Esse encaminhamento só é confiável porque a API não aceita `X-Forwarded-For`/`X-Forwarded-Proto`
de qualquer origem: a configuração (`ReverseProxy:TrustedNetworkCidr`, variável de ambiente
`API_TRUSTED_PROXY_CIDR`, padrão `172.30.0.0/24` — a subnet da rede `almirante-net`) restringe a
confiança apenas à conexão que vem dessa rede interna (o próprio container do nginx), com
`ForwardLimit = 1`. Na prática:

- um cliente que envia `X-Forwarded-For: 1.2.3.4` diretamente para o Nginx **não consegue** fazer a
  API acreditar que esse é o IP dele: o Nginx anexa o IP real observado por ele ao final do header
  (`proxy_add_x_forwarded_for`), e a API só usa o valor mais à direita — o que o Nginx efetivamente
  viu na conexão;
- se alguém acessar a API diretamente (contornando o Nginx), a conexão não vem da rede confiável e
  o header é ignorado por completo; `RemoteIpAddress` reflete o IP real de quem conectou.

### Docker/Nginx no Windows (IIS)

O deploy Windows (IIS, via self-hosted runner) tem a mesma proteção, mas sem Docker: o job
`deploy-windows` (`.github/workflows/backend-deploy.yml`) instala o Nginx nativo para Windows em
`C:\nginx` (uma vez só; nos deploys seguintes só atualiza a config) e o registra numa Tarefa
Agendada do Windows para iniciar sozinho com a máquina.

```text
Cliente
  |
  v
Nginx (127.0.0.1:8090)
  |
  v
IIS (127.0.0.1:<porta do site>, loopback)
```

Diferenças em relação ao Docker Compose:

- o nginx roda como processo nativo (`nginx.exe`), não em container; a config fica em
  `nginx/nginx.windows.conf` no repositório (mesmo rate limit de login do `nginx/nginx.conf`), com
  um placeholder `__IIS_PORT__` substituído pelo workflow pela porta real do site no IIS (descoberta
  dinamicamente a cada deploy — essa porta já mudou no passado, ver comentários no workflow);
- o binding do site no IIS é só em `127.0.0.1` (loopback): não é alcançável de fora desta máquina
  diretamente, só através do nginx. Esse deploy Windows é usado apenas localmente/rede interna — o
  deploy público de fato é o Linux (Docker Compose);
- `ReverseProxy:TrustedNetworkCidr` é configurado como `127.0.0.1/32` em
  `appsettings.Production.json` (arquivo local ao servidor, fora do controle de versão, preservado
  entre deploys), já que aqui o nginx e a API rodam na mesma máquina — diferente do Docker, onde a
  confiança é numa subnet inteira;
- as fotos de usuários ficam numa pasta **fora** de `C:\desbravadores\site` (o `robocopy /MIR` do deploy apagaria o
  que estivesse dentro), informada ao app pool pela variável `Media__Storage__Path`. O deploy prepara isso sozinho,
  antes de tirar o site do ar: sem a variável, usa a pasta `fotos` ao lado do site e a define no pool; sem a pasta,
  cria-a com a ACL abaixo (o pool lê, grava e apaga, sem permissão de execução; herança desligada só na raiz, nunca
  com `/T`). Uma pasta já existente mantém a ACL que tiver. O equivalente manual, como administrador:

  ```powershell
  New-Item -ItemType Directory -Force C:\desbravadores\fotos | Out-Null
  icacls C:\desbravadores\fotos /inheritance:r /grant:r "IIS AppPool\Almirante:(OI)(CI)(R,W,D)" '*S-1-5-18:(OI)(CI)F' '*S-1-5-32-544:(OI)(CI)F'
  Add-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Name '.' `
    -Filter "system.applicationHost/applicationPools/add[@name='Almirante']/environmentVariables" `
    -Value @{ name = 'Media__Storage__Path'; value = 'C:\desbravadores\fotos' }
  ```

- o hub SignalR de notificações (issue #130) precisa do recurso **WebSocket Protocol** do IIS; sem ele, o cliente
  cai para long polling. O handshake WebSocket do navegador leva o `access_token` na query, então o log W3C do site
  não pode gravar `UriQuery`. O deploy garante as duas coisas antes de tirar o site do ar (passo "Garantir WebSocket
  no IIS e log sem query string"). O equivalente manual, como administrador (depois, pare e inicie o pool):

  ```powershell
  Enable-WindowsOptionalFeature -Online -FeatureName IIS-WebSockets -All -NoRestart
  $filtro = "system.applicationHost/sites/site[@name='Almirante.Api']/logFile"
  $campos = "$(Get-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter $filtro -Name logExtFileFlags)"
  Set-WebConfigurationProperty -PSPath 'MACHINE/WEBROOT/APPHOST' -Filter $filtro -Name logExtFileFlags `
    -Value (($campos -split ',' | Where-Object { $_.Trim() -ne 'UriQuery' }) -join ',')
  ```

O `.NET Aspire` (seção abaixo) continua executando a API diretamente, sem Nginx, em desenvolvimento
local — a proteção de rate limit só se aplica aos dois caminhos de deploy (Docker Compose e IIS).

## Executar com .NET Aspire

### Pré-requisitos

- SDK do .NET 10;
- runtime de contêiner compatível com o Aspire.

Execute o AppHost:

```bash
dotnet run --project src/Almirante.AppHost
```

O AppHost:

- inicia um SQL Server em contêiner;
- utiliza o volume persistente `almirante-sqlserver-data`;
- executa o contêiner `sql-bootstrap` (o mesmo `scripts/sql-bootstrap.sh` do Compose), que cria o banco `almirante` e as identidades SQL da API (administrativa dedicada e de runtime, sem privilégio de servidor);
- aguarda o bootstrap terminar;
- inicia a API com essas identidades (o AppHost não repassa o `sa` a ela) e exibe os endereços dos recursos no painel do Aspire.

Nenhuma credencial fica versionada. Antes da primeira execução, defina os segredos locais fora do Git:

```bash
dotnet user-secrets set "Parameters:sql-password" "<senha do sa do SQL Server>" --project src/Almirante.AppHost
dotnet user-secrets set "Parameters:sql-admin-password" "<senha administrativa dedicada, 16+ caracteres>" --project src/Almirante.AppHost
dotnet user-secrets set "Jwt:ActiveKeyId" "dev" --project src/Almirante.Api
dotnet user-secrets set "Jwt:Keys:dev" "<openssl rand -base64 32>" --project src/Almirante.Api
dotnet user-secrets set "SeedAdmin:Senha" "<senha forte>" --project src/Almirante.Api
```

O e-mail do administrador inicial é `admin@local.dev`. Se o volume `almirante-sqlserver-data` já existir, use a senha do SQL Server com que ele foi criado.

## Variáveis de ambiente

O arquivo `.env.example` é consumido pelo Docker Compose e documenta as configurações disponíveis:

| Variável | Finalidade | Padrão no Compose |
| --- | --- | --- |
| `SQL_SA_PASSWORD` | senha do usuário `sa` do SQL Server; usada só pelos serviços `sqlserver` e `sql-bootstrap` — a API não a recebe e recusa iniciar se receber | obrigatória |
| `SQL_ADMIN_USER` / `SQL_ADMIN_PASSWORD` | identidade administrativa dedicada da API (usuário contido criado pelo `sql-bootstrap`: migrations, concessões e rotação da senha de runtime; sem privilégio de servidor). Sem padrão e sem fallback para `sa` | obrigatórias |
| `SQL_APP_USER` / `SQL_APP_PASSWORD_ROTATION_HOURS` | identidade de runtime da API (senha aleatória rotacionada em memória) e intervalo da rotação | `almirante_user_bd` / `24` |
| `SQL_HOST_PORT` | porta do SQL Server publicada no host | `14330` |
| `SQL_TRUST_SERVER_CERTIFICATE` | aceita o certificado autoassinado do SQL Server do container; **só para desenvolvimento** — `True` em `Production` faz a API recusar iniciar (#36) | `False` |
| `API_HOST_PORT` | porta HTTP publicada no host pelo nginx (reverse proxy da API) | `8090` |
| `API_HTTPS_HOST_PORT` | porta HTTPS publicada no host pelo nginx com `compose.https.yaml` (desenvolvimento local, certificado autoassinado) | `8443` |
| `NGINX_CONF_FILE` | arquivo em `nginx/` montado como config do nginx; `nginx.tls.conf` ativa TLS publicado (redirect 80→443) com `compose.tls.yaml` | `nginx.conf` |
| `TLS_CERT_PATH` / `TLS_KEY_PATH` | caminhos, fora do Git, do certificado/chave privada reais montados por `compose.tls.yaml` | obrigatórias só com `compose.tls.yaml` |
| `DEPLOY_MODE` | modo do deploy Linux: `http`, `https` (HTTPS local em `API_HTTPS_HOST_PORT`) ou `tls` (`compose.tls.yaml`) | `http` |
| `TLS_PUBLIC_HOST` | nome DNS do certificado real; o nginx só aceita esse host no modo `tls` (a porta HTTPS é sempre 443) | obrigatória só com `compose.tls.yaml` |
| `API_ALLOWED_HOSTS` | `AllowedHosts` da API; defina num ambiente publicado em modo `http` | `*` |
| `SQL_BIND_ADDRESS` | interface onde a porta do SQL Server é publicada | `127.0.0.1` |
| `SQL_REQUIRE_TRUSTED_CERTIFICATE` | com `compose.tls.yaml`, exige certificado confiável do SQL Server (`TrustServerCertificate=False`) | `true` no overlay TLS |
| `SWAGGER_ENABLED` | liga/desliga o Swagger; vazio segue o padrão (ligado só em Development) | vazio (`false` no overlay TLS) |
| `FOTOS_HOST_PATH` | pasta do host para as fotos de usuários; sem ela, o volume nomeado `almirante-fotos` | `almirante-fotos` |
| `ASPIRE_DASHBOARD_HOST_PORT` | porta do console do Aspire, só em `127.0.0.1` | `18888` |
| `API_TRUSTED_PROXY_CIDR` | rede (CIDR) confiável para os headers X-Forwarded-For/X-Forwarded-Proto enviados pelo nginx; deve corresponder à subnet de `almirante-net` no `compose.yaml` | `172.30.0.0/24` |
| `ASPNETCORE_ENVIRONMENT` | ambiente da aplicação | `Production` |
| `JWT_ISSUER` | emissor do token JWT | `Almirante.Api` |
| `JWT_AUDIENCE` | audiência do token JWT | `Almirante.Frontend` |
| `JWT_ACTIVE_KEY_ID` | `kid` usado para novas assinaturas | `v1` |
| `JWT_KEY_V1` | chave HS256 Base64 associada a `v1` | obrigatória |
| `JWT_KEY_V2` | segunda chave, só durante/depois de uma rotação ([`docs/authentication-security.md`](docs/authentication-security.md#rotação-de-valores-expostos-pendência-operacional)) | vazia |
| `JWT_ACCESS_TOKEN_MINUTES` | duração máxima do access token | `10` |
| `AUTH_SESSION_DAYS` | limite absoluto da sessão | `7` |
| `AUTH_REFRESH_INACTIVITY_HOURS` | inatividade máxima entre login/refresh | `24` |
| `LOGIN_RATE_LIMIT_PERMITS` / `LOGIN_RATE_LIMIT_WINDOW_SECONDS` | tentativas de login por IP na janela da API | `5` / `60` |
| `LOGIN_LOCKOUT_MAX_FAILURES` / `LOGIN_LOCKOUT_FAILURE_WINDOW_MINUTES` / `LOGIN_LOCKOUT_MINUTES` | lockout temporário por conta | `10` / `15` / `15` |
| `SEED_ADMIN_NOME` | nome do administrador inicial | `Administrador` |
| `SEED_ADMIN_EMAIL` | e-mail do administrador inicial | `admin@local.dev` |
| `SEED_ADMIN_SENHA` | senha do administrador inicial | obrigatória |
| `CORS_ORIGIN_1` | primeira origem permitida pelo CORS | `http://localhost:4200` |
| `CORS_ORIGIN_2` | segunda origem permitida pelo CORS | `http://localhost:4201` |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | endpoint OTLP; o Compose aponta para o console do Aspire (`http://aspire-dashboard:18889`) | definido pelo `compose.yaml` |

A chave decodificada deve possuir pelo menos 32 bytes aleatórios e ser diferente em cada ambiente.

## Autenticação

O login exige HTTPS e o par cookie/header CSRF. Veja o [passo a passo de login local](docs/local-login.md), incluindo certificado, cookies e cURL. Com `compose.https.yaml`, a porta HTTPS vem de `API_HTTPS_HOST_PORT` (`8443` por padrão). A porta `API_HOST_PORT` atende HTTP e não deve ser usada para autenticação.

A resposta contém somente `token.accessToken` e `token.expiresAtUtc`; consulte o perfil atual em `/api/Auth/Me`. Nos endpoints protegidos, envie:

```http
Authorization: Bearer SEU_TOKEN
```

O logout revoga persistentemente a sessão apresentada (tabela `AuthSession` no SQL Server); o refresh cookie é removido e um novo login é exigido.

O antiforgery do ASP.NET Core vincula o CSRF ao usuário autenticado no momento em que ele foi emitido. Se o cliente envia `Authorization: Bearer` em toda requisição, peça um novo `GET /api/Auth/csrf` depois do login antes de chamar `refresh`/`logout` com esse header — reaproveitar o CSRF obtido antes do login resulta em `400` (ver [`docs/authentication-security.md`](docs/authentication-security.md)).

| Método | Rota | Comportamento |
| --- | --- | --- |
| `GET` | `/api/Auth/csrf` | emite a proteção antiforgery para os fluxos com cookie |
| `POST` | `/api/Auth/login` | valida credenciais, cria sessão e retorna somente o access token |
| `POST` | `/api/Auth/refresh` | rotaciona o refresh cookie e retorna novo access token |
| `POST` | `/api/Auth/logout` | revoga persistentemente a sessão apresentada e remove o cookie |
| `GET` | `/api/Auth/Me` | retorna o perfil do usuário autenticado (qualquer cargo) |
| `POST` | `/api/Auth/alterar-senha` | troca a própria senha com a senha atual; revoga todas as sessões (novo login obrigatório) |
| `POST` | `/api/Auth/recuperacao-senha/solicitar` | pedido de ajuda sem login; sempre `202` genérico, sem e-mail nem token |
| `POST` | `/api/Auth/recuperacao-senha/confirmar` | conclui a recuperação com a autorização entregue pessoalmente pelo responsável |

Troca de senha de outro usuário e recuperação assistida (`/api/Usuarios/{id}/alterar-senha`, `/api/Usuarios/recuperacao-senha/pendentes`,
`/api/Usuarios/{id}/recuperacao-senha/autorizacao`) seguem as regras por alvo do banco (matriz inicial: ADM e DIR → SEC, TES e DS;
SEC → DS), confirmadas com a senha do responsável. Política de senha (15 a 128 caracteres), auditoria, concorrência, notificação e limites em
[`docs/senhas.md`](docs/senhas.md). Nenhum e-mail é enviado: não há provedor configurado.

Cadastros, autoatendimento e rotas de apoio (a lista completa de rotas, com código e testes, está em
[`docs/rastreabilidade.md`](docs/rastreabilidade.md)):

| Método | Rota | Comportamento |
| --- | --- | --- |
| `GET` | `/api/Usuarios` | lista os usuários ordenados por nome (ADM, DIR, DIRA, SEC) |
| `POST` | `/api/Usuarios` | cadastra um usuário (`201`; CPF obrigatório e único, RG conforme `ehCin`, endereço pelo ViaCEP) |
| `PUT` | `/api/Usuarios/{id}` | atualiza; `nome`, `email` e `cargoId` obrigatórios, demais campos omitidos mantêm o valor, `null` remove (regras abaixo) |
| `PATCH` | `/api/Usuarios/{id}` | edição parcial: só os campos enviados mudam; `nome`, `email` e `cargoId` omitidos também mantêm o gravado (issue #193, abaixo) |
| `DELETE` | `/api/Usuarios/{id}` | exclusão lógica: inativa o usuário e revoga as sessões dele |
| `POST` | `/api/Usuarios/{usuarioId}/alterar-senha` | troca a senha de outro usuário pela matriz de cargos ([`docs/senhas.md`](docs/senhas.md)) |
| `GET` | `/api/Usuarios/recuperacao-senha/pendentes` | pedidos de recuperação que o responsável pode atender |
| `POST` | `/api/Usuarios/{usuarioId}/recuperacao-senha/autorizacao` | emite a autorização de recuperação entregue pessoalmente |
| `PUT` | `/api/Usuarios/{id}/foto` | envia ou substitui a foto de perfil (multipart, campo `arquivo`; ADM, DIR, DIRA, SEC) |
| `GET` | `/api/Usuarios/{id}/foto` | baixa a foto (WebP gerado pela API; ADM, DIR, DIRA, SEC) |
| `DELETE` | `/api/Usuarios/{id}/foto` | remove a foto (ADM, DIR, DIRA, SEC) |
| `GET` | `/api/Membros` | id, nome e cargo dos membros ativos, para seletores (ADM, DIR, DIRA, SEC, TES) |
| `GET` / `PUT` | `/api/Me` | dados do próprio usuário / atualização dos dados pessoais permitidos (qualquer cargo) |
| `GET` / `PUT` / `DELETE` | `/api/Me/foto` | a própria foto (qualquer cargo) |
| `GET` | `/api/Me/Eventos`, `/api/Me/Eventos/{id}` | eventos de que o usuário participa (qualquer cargo) |
| `GET` | `/api/Cep/{cep}` | consulta o CEP no ViaCEP para preencher o endereço (qualquer cargo; nada é gravado) |
| `GET` | `/api/Cargos` | lista os cargos, com `sistemaProtegido` e `versao` (`cargos.consultar`) |
| `GET` | `/api/Me/Permissoes` | permissões efetivas do próprio usuário e `versaoAutorizacao` (qualquer cargo) |
| `GET` | `/health` | informa a prontidão da aplicação |
| `GET` | `/alive` | informa se a aplicação está ativa |

**Cargos e permissões (issue #182).** Os acessos vêm do banco: cada rota exige uma permissão do catálogo (`GET /api/Permissoes`),
concedida ao cargo em `CargoPermissoes`; as operações sobre outro usuário exigem também uma regra por alvo (`CargoRegrasAlvo`). Os
cargos entre parênteses nas tabelas deste README são a **matriz inicial** semeada pela migration `AddRbacDinamico` e pelo
seed. O perfil de sistema protegido (ADM) administra pela API, sem deploy e com efeito na próxima requisição do usuário afetado:

| Método | Rota | Comportamento |
| --- | --- | --- |
| `POST` | `/api/Cargos` | cria um cargo (perfil) sem permissões; `role` única, normalizada e imutável |
| `PUT` | `/api/Cargos/{id}` | altera nome e descrição |
| `POST` | `/api/Cargos/{id}/Desativar`, `/api/Cargos/{id}/Reativar` | desativa (só sem usuários ativos e nunca o perfil protegido) ou reativa |
| `GET` / `PUT` | `/api/Cargos/{id}/Permissoes` | consulta / substitui de uma vez as permissões do cargo |
| `GET` / `PUT` | `/api/Cargos/{id}/RegrasAlvo` | consulta / substitui de uma vez as regras por alvo do cargo |

Toda escrita exige `versao` (`409` se mudou, sem sobrescrever), `motivo`, `senhaAtualSolicitante` e `X-CSRF-TOKEN`, e grava o histórico
imutável `Autorizacao_historico`. Detalhes, limites contra escalada de privilégio e migração em
[`docs/authentication-security.md`](docs/authentication-security.md#rbac-dinâmico-182) e na
[ADR-0017](docs/architecture/adr/0017-gerenciar-cargos-e-permissoes-pelo-banco-com-rbac-dinamico.md).

**Dados pessoais de usuários.** `POST`, `PUT` e `GET /api/Usuarios` trafegam `cpf`, `dataNascimento`
(`yyyy-MM-dd`, sem horário, não futura) e `telefone`, `null` em cadastros antigos. O **`cpf` é obrigatório no
cadastro** (`POST` sem CPF retorna `400`); no `PUT` um CPF já gravado não pode ser removido (`400`), não pode ser trocado
quando o documento está completo (abaixo), e cadastros antigos sem CPF continuam editáveis sem ele. Data de nascimento e
telefone são opcionais. O `email` de login passou a ter no máximo 100 caracteres ASCII. O CPF é aceito com ou sem máscara, precisa ter 11
dígitos com dígitos verificadores válidos e é gravado só com os dígitos; é único entre todos os usuários, inclusive
inativos (índice `UX_Usuarios_Cpf`; duplicidade gera `409`). O telefone é fixo (10 dígitos, começando de 2 a 5) ou
celular (11 dígitos, começando com 9), com DDD válido, com ou sem a máscara `(11) 98765-4321`, e é gravado só com
dígitos (valores antigos com máscara ficam como estão até serem alterados). No `PUT`, um desses campos **omitido**
mantém o valor atual, e `null` (ou `""` em `cpf`/`telefone`) o remove (exceto o CPF gravado, acima). Alteração e
exclusão lógica gravam o estado anterior completo, incluindo esses campos, em `_usuarios_hist`, pela trigger
`TR_Usuarios_Historico`, na mesma transação.

**RG, tipo sanguíneo e doenças/alergias.** Tipo sanguíneo e doenças/alergias são opcionais, e o RG depende de `ehCin` (abaixo)
(`null` quando não informados ou em cadastros antigos; nenhum valor padrão é inventado); seguem a mesma regra de omissão/limpeza
no `PUT`. `rg`: até 20 caracteres (letras sem
acento, dígitos, ponto, hífen, barra e espaço, com ao menos um dígito), gravado como informado e não único.
`tipoSanguineo`: `A+`, `A-`, `B+`, `B-`, `AB+`, `AB-`, `O+` ou `O-` (aceita minúsculas, grava em maiúsculas; o banco
também recusa outro valor pela CHECK `CK_Usuarios_TipoSanguineo`). `doencasAlergias`: **um único texto livre** (um
`textarea` no frontend, com quebras de linha) com doenças, alergias e cuidados de saúde, até 2000 caracteres na página
1252 (acentos sim, emojis não); acima do limite é recusado com `400`, nunca truncado. São dados sensíveis: saem só em
`/api/Usuarios` (mesma autorização do CRUD), nunca em `/api/Auth/Me`, e não são registrados em log.

**Documento: CIN e validade (issue #131).** `ehCin` é `true` quando o documento de identidade do usuário é a Carteira de
Identidade Nacional; omitido no `POST` grava `false`, e cadastros antigos ficam `false`. `dataExpiracao` é a data de
validade desse documento (`yyyy-MM-dd`, opcional, `null` em cadastros antigos, pode estar no passado); nada bloqueia login
por validade nem a liga a `ehCin`. No `PUT`, omitidos mantêm o valor gravado; `ehCin: false` é gravado (não é omissão) e
`ehCin: null` é recusado com `400`; `dataExpiracao: null` remove a data.

`ehCin` decide se o **RG é obrigatório**: a CIN usa o CPF como número, então com `ehCin: true` só o CPF é exigido e o `rg` é
opcional (pode ser informado e continua gravado); com `ehCin: false` (ou omitido no `POST`) o `rg` é obrigatório (`400` em
`errors["Rg"]`). No `PUT` a regra usa os valores efetivos (corpo ou gravados) e segue o padrão do CPF: com `ehCin` false, um RG
gravado não pode ser removido, sair da CIN exige RG e quem informa `rg` ou `ehCin` no corpo precisa ter RG; um cadastro antigo
sem RG e sem CIN que não envia esses campos continua editável.

**Documento completo não muda.** Com o documento completo gravado (CPF com RG, ou CPF com `ehCin: true`), `cpf`, `rg` e `ehCin`
não podem mais ser alterados, por nenhum cargo, nem em `PUT /api/Usuarios/{id}` nem em `PUT /api/Me`: a tentativa retorna `400`
com a mensagem em `errors["Cpf"]`, `errors["Rg"]` ou `errors["EhCin"]` e nada é gravado. Omitir esses campos ou reenviar o valor
gravado (o CPF com ou sem máscara) é aceito. Um cadastro antigo com documento incompleto (sem CPF, ou com CPF sem RG e sem CIN)
continua podendo ser completado; depois disso, também fica travado.

**Endereço (issue #131).** O cliente envia `endereco: { cep, numero, complemento }` e a API consulta o
[ViaCEP](https://viacep.com.br) e grava cada campo em sua coluna (`Usuarios.Endereco*`, `varchar`): `cep` (8 dígitos, sem
hífen, zeros à esquerda preservados), `logradouro`, `complementoCep` (o complemento do próprio CEP, ex.: "lado ímpar"),
`unidade`, `bairro`, `localidade`, `uf`, `estado`, `regiao`, `ibge`, `gia`, `ddd` e `siafi`, junto de `numero` (até 20) e
`complemento` (o do usuário, até 100). Campos que o ViaCEP devolve vazios ficam `null`; nenhum valor é inventado. O CEP é
aceito com ou sem hífen (`04382-160` ou `04382160`); outro formato é `400` sem chamar o ViaCEP. A resposta de
`/api/Usuarios` traz o objeto `endereco` (`null` sem endereço) e, como os dados de saúde, ele não sai em `/api/Auth/Me` nem
é registrado em log (o cliente do ViaCEP não usa o log padrão do `HttpClient`, que gravaria a URL com o CEP). Para preencher o formulário antes de salvar, use `GET /api/Cep/{cep}` (mesmos campos do
ViaCEP, com `complemento` = complemento do CEP).

No `PUT`, `endereco` omitido mantém tudo; `null` (ou `cep` `null`/`""`) remove o endereço inteiro; dentro do objeto, `cep`,
`numero` e `complemento` omitidos mantêm o valor gravado. Só um CEP **diferente** do gravado é consultado; aí todos os dados
do CEP são substituídos e `numero`/`complemento` omitidos ficam vazios (eram do endereço anterior). CEP inexistente retorna
`400` (`errors["Endereco.Cep"]`); ViaCEP fora do ar, lento ou com resposta fora do contrato (CEP trocado, campo longo
demais, caracteres fora da página 1252, código não numérico) retorna `503` — em todos esses casos **nada é gravado** e o
endereço anterior fica intacto. A consulta do `PUT` é feita antes da transação, sem segurar o lock da linha. A CHECK
`CK_Usuarios_Endereco` garante no banco que sem CEP não há nenhum campo de endereço e que, com CEP, há 8 dígitos, cidade e UF.
`ehCin`, `dataExpiracao` e todos os campos do endereço entram no estado anterior gravado em `_usuarios_hist` pela trigger
`TR_Usuarios_Historico`, inclusive quando só eles mudam (`ehCin` fica `null` nas linhas de histórico anteriores à migration
`AddUsuariosCinExpiracaoEndereco`).

| Configuração (`ViaCep`) | Padrão | O que controla |
| --- | --- | --- |
| `BaseUrl` | `https://viacep.com.br/ws/` | endereço do serviço (só `https`, terminado em `/`) |
| `TimeoutMs` | `5000` | prazo total de uma consulta (200 a 30000), com uma nova tentativa rápida em falha transitória (5xx, 408, 429, rede) |

**Responsável (issues #112 e #131).** `responsavelNome`, `responsavelEmail`, `responsavelCpf` e `responsavelTelefone`
seguem as mesmas regras dos campos equivalentes do usuário (o CPF do responsável não é único e não pode ser igual ao
do próprio usuário; o nome aceita acentos, mas não emojis nem outros alfabetos, porque a coluna é `varchar`). Nome e
e-mail do responsável são **obrigatórios quando o usuário tem menos de 18 anos** na data de hoje (fuso
`Clube:FusoHorario`, padrão `America/Sao_Paulo`); para maior de idade, ou sem data de nascimento, são opcionais. A
idade é contada no calendário, dia a dia: a pessoa é menor até a véspera do 18º aniversário, e quem nasceu em 29/02
completa 18 anos em 01/03 (Código Civil, art. 132, §3º). No `PUT`, a regra usa a data de nascimento e os dados do
responsável **efetivos**: os do corpo ou, quando omitidos, os já gravados.

**Edição parcial (issue #193).** `PATCH /api/Usuarios/{id}` aceita o mesmo corpo do `PUT`, mas **todo** campo omitido mantém o
valor gravado, inclusive `nome`, `email` e `cargoId`. Assim, a tela de edição pode enviar só o que mudou
(`{ "telefone": "(11) 98765-4321" }`) sem regravar nome, e-mail ou cargo lidos quando o formulário abriu. Os valores omitidos vêm da linha travada
dentro da transação, então uma alteração de outro campo feita por outra pessoa nesse intervalo é preservada. `nome`, `email` e
`cargoId`, quando enviados, seguem as regras do `PUT` e não aceitam `null` nem `""` (`400`), porque não podem ser removidos; nos
demais campos, `null` remove, com as mesmas exceções do `PUT` (CPF gravado, documento completo, `ehCin`). Documento,
responsável, CEP, inatividade e unicidade de e-mail e CPF são verificados sobre o estado resultante, e qualquer falha recusa a
requisição inteira: nada é gravado pela metade. Corpo sem nenhum campo retorna `400` em `errors["corpo"]`. Permissões: as do
`PUT` (`usuarios.editar` e regra por alvo para o cargo atual e, se `cargoId` for enviado, para o novo). O estado anterior vai
para `_usuarios_hist` como em qualquer alteração. O `PUT` continua com o contrato completo para os clientes existentes.

**Foto de perfil (issue #116).** `PUT /api/Usuarios/{id}/foto` recebe `multipart/form-data` com um único campo
`arquivo` (JPEG, PNG ou WebP, com extensão, `Content-Type` e assinatura coincidentes). A API decodifica a imagem,
aplica a orientação do EXIF, remove todos os metadados (EXIF com GPS, XMP, IPTC, perfil de cor) e regrava em WebP de no
máximo 1024x1024; o original nunca é guardado. O banco grava só o caminho relativo (`Usuarios.FotoCaminho`) e o arquivo
fica na pasta `Media:Storage:Path`, fora do site. A troca apaga a foto anterior só depois de gravar a nova, e a troca ou
remoção vai para `_usuarios_hist`. A listagem traz `fotoUrl` (`null` sem foto). Mesma autorização do CRUD de usuários
(hierarquia de cargos: só um Administrador gerencia a foto de um Administrador, e só a diretoria a de cargos de gestão);
o próprio usuário gerencia a sua em `/api/Me/foto`; o envio exige usuário ativo, a remoção vale também para
inativo. Respostas: `400` multipart inválido, `404`, `409` usuário inativo, `413` acima do limite, `415` formato ou
`Content-Encoding` não suportado, `422` imagem inválida ou fora dos limites, `429` excesso de envios (com
`Retry-After`), `503` armazenamento indisponível. Decisão e alternativas: [ADR-0011](docs/architecture/adr/0011-armazenar-fotos-em-disco-fora-do-site-e-servir-pela-api.md).

No Angular, a foto não pode ser exibida com uma `<img src>` comum, porque ela não envia o token: busque com
`HttpClient` (`responseType: 'blob'`) e use `URL.createObjectURL`. A CSP do front precisa aceitar `img-src blob:`. A
resposta tem `ETag` (muda a cada troca) e `Cache-Control: private, no-cache`.

| Configuração (`Media:Images`) | Padrão | O que limita |
| --- | --- | --- |
| `MaxUploadSizeMb` | `10` | tamanho do arquivo enviado (o nginx aceita 11 MB só nessa rota) |
| `MinWidth` / `MinHeight` | `64` | dimensões mínimas da imagem enviada |
| `MaxMegapixels` | `25` | pixels da imagem enviada, conferidos no cabeçalho antes de decodificar |
| `MaxWidth` / `MaxHeight` | `1024` | dimensões da foto gravada (nunca amplia) |
| `WebpQuality` / `MinWebpQuality` | `82` / `60` | qualidade inicial e mínima do WebP gravado |
| `MaxStoredSizeMb` | `1` | tamanho da foto gravada (a qualidade baixa até caber) |
| `ProcessingTimeoutMs` | `10000` | prazo do processamento de uma imagem |
| `MaxConcurrentProcessing` | `2` | imagens processadas ao mesmo tempo (fila curta, depois `429`) |
| `UploadsPerUserPerWindow` / `UploadWindowMinutes` | `10` / `10` | envios por usuário na janela |

`Media:Storage:Path` é obrigatório fora de Development (em Development, sem valor, usa uma pasta descartável no
temp) e a API não sobe se ele for relativo, estiver dentro do site ou não aceitar escrita. No Docker Compose ele aponta
para o volume nomeado `almirante-fotos`, ou para a pasta do host em `FOTOS_HOST_PATH`, quando definida. O deploy Linux
define `$HOME/almirante/fotos` (ao lado do `.env` fixo) e cria a pasta com dono `app` e modo `700`. Na primeira vez,
copia as fotos que já estivessem no volume, que é mantido. Para ver ou copiar os arquivos, use `sudo` ou um container.
No IIS, veja [Docker/Nginx no Windows (IIS)](#dockernginx-no-windows-iis).
Uma faxina diária remove gravações interrompidas e fotos sem referência no banco
(`Media:Storage:LimpezaHabilitada`).

## Lançamentos

O agregado financeiro possui um único fluxo de criação, protegido pelas permissões `financeiro.lancamentos.*` e
`financeiro.pagamentos.registrar` (inicialmente `ADM`, `DIR`, `DIRA` e `TES`; o Secretário não opera lançamentos nem pagamentos). Sem autenticação
válida a resposta é `401`; autenticado com outro cargo, `403`.

| Método | Rota | Finalidade |
|---|---|---|
| `GET` | `/api/Lancamentos` | Lista somente lançamentos ativos, com paginação e filtros |
| `GET` | `/api/Lancamentos/{id}` | Consulta um lançamento ativo; destino do `Location` da criação individual |
| `POST` | `/api/Lancamentos/Registrar` | Registra para um membro ou, atomicamente, para todos |
| `PUT` | `/api/Lancamentos/{id}` | Atualiza campos permitidos (não marca como `Pago`) |
| `POST` | `/api/Lancamentos/{id}/Pagamento` | Registra o pagamento efetivo (data e valor liquidados) |
| `PUT` | `/api/Lancamentos/{id}/Pagamento` | Corrige data e/ou valor de um pagamento já registrado |
| `DELETE` | `/api/Lancamentos/{id}` | Exclusão lógica auditada, com motivo |

O contrato canônico de criação é:

```json
{
  "membroId": "3fa85f64-5717-4562-b3fc-2c963f66afa6",
  "finalidade": "Mensalidade",
  "descricao": "Mensalidade de outubro",
  "categoria": "Clube",
  "tipoFluxo": "Entrada",
  "valor": 50.00,
  "vencimento": "2026-10-10",
  "aplicarATodosOsMembros": false
}
```

`membroId` é obrigatório no modo individual e deve ser nulo no modo geral. O servidor obtém o
nome por `Usuarios`, define novos lançamentos como `Pendente` e trabalha exclusivamente em BRL;
por isso nome, status e moeda não fazem parte do request. `Vencimento` é `DateOnly` e não aceita
datas passadas.

No modo geral (`aplicarATodosOsMembros: true`), `Idempotency-Key` é obrigatório e limitado a 100 caracteres. Uma única
operação carrega os IDs elegíveis, insere o lote com `AddRange`/`SaveChanges` atômico e registra
`OperacaoId`. Repetir chave e payload devolve a operação existente; mudar o payload resulta em
`409 Conflict`. O hash inclui finalidade, descrição, categoria, fluxo, valor e vencimento.

No modo individual, `Idempotency-Key` é opcional (issue #130). Sem a chave, nada muda: cada `POST`
é uma nova cobrança, mesmo com conteúdo igual. Com a chave, reenviar a mesma chave e os mesmos dados
devolve `200` com o lançamento já criado, sem duplicar o lançamento nem a notificação. A mesma chave
com outro conteúdo, outro membro ou usada no outro modo devolve `409`. A operação fica em
`LancamentosOperacoes`, com `OperacaoId` no lançamento.

`DELETE` recebe `{ "motivo": "..." }`, apenas muda `Ativo` para `false` e mantém a auditoria por
trigger/`SESSION_CONTEXT`. Listagens projetam o nome com JOIN, sem armazená-lo em `Lancamentos` e
sem N+1. `Finalidade` (Mensalidade, Campori etc.) é a natureza; `TipoFluxo` (Entrada/Saida) é a
direção financeira, portanto ambos permanecem.

Categoria, status e fluxo são enums com valores explícitos e `Description`:

| Campo | Valores |
|---|---|
| `CategoriaLancamento` | `0 = Evento`, `1 = Clube` |
| `StatusLancamento` | `0 = Pendente`, `1 = Pago`, `2 = Atrasado` |
| `TipoFluxoLancamento` | `0 = Entrada`, `1 = Saida` (descrição: “Saída”) |

### Atualização automática para Atrasado (issue #184)

A rotina `LancamentosAtrasadosService` (`BackgroundService`) marca como `Atrasado` todo lançamento
**ativo** e `Pendente` cujo `Vencimento` é **anterior a hoje** na data civil do clube
(`Clube:FusoHorario`, `DataCivil.Hoje()`, não a data UTC). Vale para `Entrada` e `Saida`.

- Vencimento igual a hoje continua `Pendente`; só fica atrasado a partir do dia seguinte. `Pago`
  nunca muda e lançamentos inativos não são tocados.
- Roda na subida da API e depois a cada hora, ou logo após a meia-noite do clube se ela vier antes.
- A atualização é em lote no banco, em blocos de 500, cada bloco numa transação: lê as linhas com
  `UPDLOCK, READPAST`, aplica `ExecuteUpdateAsync` (`Status`, `DataAtualizacao`, e
  `AtualizadoPorUsuarioId = NULL`, que indica alteração do sistema) e grava as notificações. Outra
  instância pula as linhas travadas, e depois do commit elas já não são `Pendente`: duas instâncias
  ou duas execuções seguidas não duplicam nada. Um `PUT` ou pagamento simultâneo espera o bloco
  terminar (no máximo recebe o `409` de concorrência de sempre e pode reenviar).
- Falha numa execução só gera log de erro; a API continua no ar e a próxima execução tenta de novo.
- Cada débito (lançamento de `Entrada` com membro) que passa a `Atrasado` gera, na mesma transação, a
  notificação `DebitoAtrasado` para o membro (ver [`docs/notificacoes.md`](docs/notificacoes.md)).
- `PUT /api/Lancamentos/{id}` recusa com `400` a troca do status para `Pendente` quando o vencimento
  (o enviado no mesmo pedido ou o atual) é anterior a hoje no fuso do clube: a rotina o marcaria de
  novo. Reenviar o status atual e mudar só o vencimento continuam aceitos. O registro de pagamento
  aceita lançamentos `Atrasado`, como antes.
- Eventos: só lançamento `Pago` trava o cadastro, e ainda assim o valor pode diminuir com devolução (ver [Eventos](#eventos)).

O JSON continua retornando nomes textuais; criação e atualização aceitam tanto nomes quanto
os códigos numéricos correspondentes e rejeitam valores fora do enum. `status` na listagem
aceita nome, código ou `Todos`. Clientes que enviavam `tipoFluxo: "Despesa"` devem passar a
usar `"Saida"` ou `1`. A descrição com acento é metadado do enum; o nome no JSON é `Saida`.

**Ordem da listagem (issue #99).** Sem filtros ativos em `GET /api/Lancamentos` (`search`,
`status`, `finalidade` e `vencimento` ausentes; `status`/`finalidade` = `Todos` contam como
ausentes), os itens saem por prioridade de status: `Atrasado`, depois `Pendente`, depois `Pago`.
Dentro do mesmo status vale o critério anterior (vencimento mais recente primeiro, `Id` como
desempate), o que mantém a ordem estável entre as páginas. Com qualquer filtro ativo, a ordem
continua sendo só vencimento mais recente primeiro e `Id`.

`LancamentosService` coordena consultas e alterações individuais. `LancamentoGeralService`
cuida da criação atômica em lote/idempotência; `LancamentoExclusaoService`, da transação e
contexto SQL de auditoria. `LancamentoMapping` centraliza a projeção das respostas.

### Pagamentos (issue #129)

Um lançamento só representa dinheiro efetivamente movimentado depois que o pagamento é
**registrado** com a data e o valor reais. `Valor` continua sendo o valor previsto (original).

| Campo da resposta | Significado |
|---|---|
| `dataPagamento` | Data efetiva da liquidação (`yyyy-MM-dd`); `null` sem pagamento registrado |
| `valorPago` | Valor efetivamente pago/recebido; `null` sem pagamento registrado; nunca presumido a partir de `valor` |
| `valorRestante` | Calculado, não persistido: `valor − valorPago` com pagamento; `valor` sem pagamento; `null` em "Pago" histórico sem dados |
| `pagamentoRegistradoPorUsuarioId` / `pagamentoRegistradoEmUtc` | Quem registrou ou corrigiu por último o pagamento, e quando (UTC) |

`POST /api/Lancamentos/{id}/Pagamento` registra e `PUT /api/Lancamentos/{id}/Pagamento` corrige,
ambos com o corpo:

```json
{ "dataPagamento": "2026-10-15", "valorPago": 50.00 }
```

Regras:

- `dataPagamento` é obrigatória e não pode ser futura (hoje no fuso do clube, `Clube:FusoHorario`);
  pode ser diferente do vencimento.
- `valorPago` é obrigatório, maior que zero, com até 2 casas decimais e **no máximo** o `valor` do
  lançamento. Um valor menor quita o lançamento com abatimento (`valorRestante` mostra a diferença);
  **não há pagamento parcial** com saldo em aberto.
- O registro marca o lançamento como `Pago` e grava o responsável a partir do token (nunca do corpo),
  além de `DataAtualizacao`/`AtualizadoPorUsuarioId`.
- `POST` aceita lançamentos `Pendente`, `Atrasado` ou "Pago" histórico sem dados (regularização).
  Repetir o `POST` depois de registrado retorna `409` (use o `PUT`); `PUT` sem pagamento registrado
  também retorna `409`.
- `PUT /api/Lancamentos/{id}` não marca mais como `Pago` (`409` orientando o endpoint dedicado). Em
  lançamento com pagamento registrado, ele não altera `status`, `valor` nem `tipoFluxo` (`409`);
  descrição, finalidade, categoria e vencimento continuam editáveis. Estorno (desfazer um pagamento)
  não existe nesta versão; a exclusão lógica continua disponível e copia os dados de pagamento para
  `lancamentos_deletados`.
- Concorrência: `Valor`, `Status`, `DataPagamento` e `ValorPago` são tokens de concorrência do EF;
  duas confirmações simultâneas resultam em um `200` e `409` para as demais, nunca em pagamento
  duplicado. Lançamentos de evento seguem a mesma ordem de locks de `/api/Eventos` (linha do
  evento antes do lançamento), com retentativa segura.
- O banco garante a coerência com `CK_Lancamentos_Pagamento`: ou nenhum campo de pagamento, ou
  status `Pago` com data, `0 < ValorPago <= Valor` e responsável.
- Respostas: `200` com o lançamento, `400` validação, `401`/`403` autorização, `404` inexistente ou
  excluído, `409` conflito.

**Lançamentos antigos.** A migration `AddLancamentosPagamento` não inventa datas nem valores: os
lançamentos já marcados como `Pago` ficam com `dataPagamento`/`valorPago` nulos, continuam `Pago` e
**não entram no dashboard** até serem regularizados com `POST /api/Lancamentos/{id}/Pagamento`
informando a data e o valor reais. `DataAtualizacao` nunca é usada como data de pagamento.

## Eventos

`/api/Eventos` cadastra **grupos de cobrança** de passeios/eventos. Cada `POST` cria um cadastro
(título, descrição, uma composição de custos e uma lista de membros) e, quando há valor a pagar, gera
**um lançamento pendente por membro**, reutilizando as regras financeiras internamente (nenhuma chamada
HTTP a `/Lancamentos`). Permissões
`eventos.consultar/criar/editar/excluir` (inicialmente `ADM`, `DIR`, `DIRA`, `SEC`, `TES`; `401` sem autenticação, `403` sem permissão):
o Secretário gerencia eventos e o Tesoureiro executa as mesmas operações, mas registrar pagamentos
continua só em `/api/Lancamentos` (`financeiro.pagamentos.registrar`). O participante consulta os próprios eventos
em `/api/Me/Eventos`. Contrato completo, exemplos e códigos no Swagger.

| Método | Rota | Resultado |
|---|---|---|
| `GET` | `/api/Eventos[?dataInicial=yyyy-MM-dd&dataFinal=yyyy-MM-dd]` | `200` `{ items, dataInicial, dataFinal, dataMinimaCadastro }` |
| `GET` | `/api/Eventos/{id}` | `200` / `404` (destino do `Location`) |
| `POST` | `/api/Eventos` (header `Idempotency-Key: <UUID>`) | `201` criado, `200` reenvio idempotente |
| `PUT` | `/api/Eventos/{id}` | `200` com cadastro, lançamentos e devoluções atualizados |
| `DELETE` | `/api/Eventos/{id}` | `204` após exclusão lógica auditada |
| `POST` | `/api/Eventos/{id}/Participantes/{membroId}/Estorno` | `200` com a devolução do valor retido do membro (issue #209) |
| `PUT` | `/api/Eventos/{id}/Situacao` | `200` com a situação do passeio inteiro (`Planejado`, `Realizado`, `Cancelado`; issue #238) |
| `POST`/`PUT` | `/api/Lancamentos/{id}/Devolucao` | `200` baixa/correção da devolução (`financeiro.pagamentos.registrar`) |

**Campo `membros` = `GUID | GUID[]`.** Um único GUID (`"membros": "1111…"`) e um array
(`"membros": ["1111…", "2222…"]`) são a mesma operação: o `MembrosJsonConverter` normaliza para
`IReadOnlyList<Guid>` na desserialização e toda validação/regra/hash acontece depois disso, no
POST e no PUT (um único conversor). São recusados (400): `null`, `[]`, GUID vazio/inválido, tipos
JSON diferentes, repetidos (o erro cita os IDs; nada é removido em silêncio) e IDs inexistentes.
No OpenAPI o schema é `oneOf [string/uuid, array de uuid]`, com exemplos das duas formas. A
resposta devolve sempre um array.

**Título e descrição.** `titulo` é obrigatório (1–150 caracteres depois do trim, com espaços colapsados,
como o local) e identifica o evento (ex.: "Reunião de clube"). `descricao` é opcional (até 2000
caracteres depois do trim, aceita quebras de linha, padronizadas em `\n`); vazia ou só com espaços é
gravada como `null`. Os dois só aceitam caracteres da página 1252, como os demais textos. A resposta
devolve `titulo` e `descricao`, e `/api/Me/Eventos` também. A descrição do lançamento de cada participante
é `Evento - {titulo} - {dd/MM/yyyy}`. Cadastros de outro grupo do mesmo passeio (`eventoReferenciaId`)
podem ter título próprio.

**Cálculo** (`decimal` / `decimal(18,2)`, ≥ 0, no máximo 2 casas):

```text
valorPorMembro = (transporte.ehGratis ? 0 : transporte.valor)
               + (alimentacao.individual ? 0 : alimentacao.valor) + seguroObrigatorio
               + Σ itensAdicionais[].valor
total          = totalEstimado                              # nunca gravado no lançamento individual
```

Sem ajuste individual nem isenção, `total = valorPorMembro × quantidadeMembros`; com eles, `total` passa a ser a
soma das cobranças ativas (ver [Ajustes individuais, isenções e totais](#ajustes-individuais-isenções-e-totais-issue-223)).

Os cinco campos (`ehGratis`, `individual` e os três valores) são obrigatórios no corpo — zero/`false`
são válidos; valor ignorado por um booleano é normalizado para zero antes das validações.

**Evento sem valor a pagar.** Com `valorPorMembro = 0` (ex.: reunião de clube), os membros são
registrados como participantes (`evento_membros.LancamentoId = NULL`) e recebem a notificação "Não há
valor a pagar por este evento", mas **nenhum lançamento é gerado**: a resposta traz `lancamentos: []`,
`total = 0` e os `membros` normalmente, e `/api/Me/Eventos` devolve `minhaCobranca: null`. Eventos zerados
cadastrados antes desta regra mantêm os lançamentos de R$ 0,00 que já tinham.

O lançamento nasce com `Finalidade = NULL` real,
`Categoria = Evento`, `Status = Pendente`, `TipoFluxo = Entrada`, `Vencimento = dataEvento`, `Ativo`
e `EventoId`; nada disso (nem responsável, IP, total) vem do cliente.

**Datas.** `dataEvento` mínima = primeiro dia do **mês atual na referência UTC** (`TimeProvider`,
independente do fuso da máquina) — não "hoje". O `GET` sem filtro usa
`[1º dia do mês − 30 dias, último dia do mês + 30 dias]` (setembro/2026: 02/08 a 30/10); com filtro
exige as duas datas (`dataInicial <= dataFinal`) e aceita períodos históricos de **até 366 dias** (a listagem não é
paginada; período maior devolve `400`). Lista vazia é `items: []`.

**Idempotência.** Chave UUID + usuário autenticado (tabela `eventos_operacoes`, separada de
`LancamentosOperacoes`). O hash (`evento.v2`) usa apenas dados normalizados: título e local (trim +
espaços colapsados), descrição normalizada, data, booleanos, valores efetivos, seguro, `eventoReferenciaId`
e membros **ordenados**;
GUID único ≡ array de um elemento, e a ordem dos membros não importa. Mesma chave + mesma operação →
`200` com o **resultado original do POST** (o mesmo DTO, com a **versão original**) — não o estado atual: se o
cadastro foi editado ou pago depois, o `GET` mostra o estado atual e o replay continua devolvendo o original
(uma edição feita a partir dele leva `409`, pois a versão original ficou antiga). O DTO original é gravado em
`eventos_operacoes.RespostaJson` na **mesma transação** do evento, dos participantes e dos lançamentos (dois
`SaveChanges`, um commit; a rowversion só existe depois do INSERT). O replay é resolvido **antes** da regra
"data a partir do 1º dia do mês", que vale só para operações novas (reenviar em outubro um POST válido de
setembro dá `200`; chave nova com a mesma data antiga dá `400`). Dados diferentes → `409` (inclusive depois
da virada do mês); chave ausente/inválida → `400`; operação cujo evento foi excluído → `409` (nunca reativa).
Falha em qualquer etapa desfaz tudo (mesma transação), então o retry não duplica cobrança.

**Operações anteriores à resposta original.** Chaves registradas antes da coluna `RespostaJson` não têm fonte
confiável do resultado original (o estado atual pode já ter mudado), então nada é inventado: o replay delas
devolve `409` com `codigo = EVENTO_IDEMPOTENCIA_SEM_RESPOSTA_ORIGINAL` e `eventoId`, orientando a consultar
o evento existente (`GET /api/Eventos/{id}`); a chave não é apagada e nada é recriado.

**Mesmo passeio, preços diferentes.** `eventoReferenciaId` (opcional) aponta para um cadastro ativo;
o servidor mantém o `eventoGrupoId`, exige mesma data e local (`400` por campo) e responde `404` se
a referência não existe/está inativa. Um membro só pode estar em **um** cadastro ativo por
`eventoGrupoId` (`409` com os IDs; garantido também no banco por índice único filtrado
`UX_evento_membros_grupo_membro_ativo`). Exemplo Ibirapuera: 8 × R$ 20 + 2 × R$ 5 = R$ 170.

**Concorrência.** `versao` (base64 do `rowversion`) vem em toda resposta e é exigida no PUT/DELETE
(`409` se desatualizada). A **mudança de status de um lançamento do evento também altera a versão**,
então um PUT/DELETE feito com versão anterior ao pagamento é recusado. Ordem única de locks, sem deadlock:
(1) coordenador do passeio — `sp_getapplock` exclusivo por `eventoGrupoId`, preso à transação, com espera
limitada (`409` ao esgotar) — em POST com `eventoReferenciaId`, PUT e DELETE; (2) linha do cadastro (`UPDATE`
com a `versao`); (3) participações e lançamentos. O pagamento usa só (2) e (3). Cada tentativa do retry do
pagamento recarrega o estado sob o lock e, se o commit falhar de forma ambígua, verifica no banco se ele
foi efetivado antes de responder sucesso.

**PUT.** Campos editáveis = os do POST + `versao` (+ `motivo`); não altera `id`, `eventoGrupoId`,
`eventoReferenciaId`, total, valor por membro nem status. Sem lançamento `Pago`: mantidos são atualizados,
novos ganham lançamento pendente e removidos são desativados (participação + lançamento, com auditoria
do trigger de lançamentos) — `motivo` (1–255) é obrigatório quando há remoção. Valor por membro que
passa de zero a positivo cria o lançamento pendente de cada participante que ainda não tinha; de positivo
a zero, desativa as cobranças (com auditoria em `lancamentos_deletados`, `motivo` obrigatório) e mantém os
participantes, agora sem lançamento. Participantes adicionados a um evento sem valor não ganham lançamento.
`Atrasado` é só um
`Pendente` vencido (issue #184): acompanha o novo valor e a nova data e volta a `Pendente` se a nova data
ainda não passou (com data passada, o `Pendente` fica para a rotina de vencimento). Com algum lançamento
`Pago` (issue #209): o valor por membro **pode diminuir** (inclusive a zero) e gera devoluções (ver
[Devoluções](#devoluções-issue-209)); **aumento**, outra composição de custos com o **mesmo total**
(transporte, `ehGratis`, alimentação, `individual`, seguro), **inclusão** de participantes e mudança de
**data** continuam em `409`. Quem **não pagou** pode ser removido normalmente; quem **pagou** só sai antes da
data do evento depois do estorno concluído, e no dia do evento ou depois sai sem devolução. **Local**,
**título** e **descrição** podem ser corrigidos (a descrição de todos os lançamentos e devoluções acompanha o
novo título; valor, vencimento e status do pagamento não mudam). Pagamentos nunca voltam a pendente.
Data/local não mudam por PUT isolado quando o passeio
tem mais de um cadastro ativo (`409`). A data só é validada contra o mês atual se for alterada.

**DELETE** `{ "motivo": "...", "versao": "..." }`: exclusão lógica (`Ativo = false`) do cadastro, das
participações e dos lançamentos em aberto (`Pendente` ou `Atrasado`), na mesma transação; outros grupos do
passeio permanecem. Enquanto houver **valor retido** (pagamento que não foi devolvido por inteiro, ou
devolução ainda não baixada) → `409` sem alterar nada. Com todos os estornos concluídos a exclusão passa, e
os pagamentos e devoluções baixadas **continuam ativos**: são entrada e saída que aconteceram de fato e
seguem no caixa. Inexistente/já excluído → `404`.

#### Devoluções (issue #209)

Quando quem já pagou deve receber dinheiro de volta, o sistema cria uma **devolução**: um lançamento de
`Saida` do mesmo membro e do mesmo evento, `Categoria = Evento`, `Status = Pendente`, `Vencimento` = hoje no
fuso do clube, descrição `Devolução - Evento - {titulo} - {dd/MM/yyyy}`, ligado ao pagamento de origem por
`lancamentoOrigemId` e com o `motivo` informado (`devolucaoMotivo`). O pagamento original **nunca muda**.
Cada devolução notifica o membro (`DevolucaoEvento`, ver [`docs/notificacoes.md`](docs/notificacoes.md)).

- **Redução do valor** (`PUT /api/Eventos/{id}` com valor por membro menor, `motivo` obrigatório): para cada
  pagamento ativo do cadastro, `devolução = max(0, valorPago − novo valor por membro − devoluções já geradas
  para ele)`. Reduções seguidas somam (50 → 30 devolve 20; 30 → 0 devolve mais 30). Pagamento parcial: se
  o `valorPago` não passa do novo valor, o saldo que faltava é cancelado (o lançamento continua `Pago`) e não
  há devolução; na zeragem, devolve tudo o que foi pago. As cobranças em aberto acompanham o novo valor, ou
  são canceladas no zero.
- **Situação operacional do passeio** (`PUT /api/Eventos/{id}/Situacao`, corpo `{ situacao, versao, motivo? }`, permissão
  `eventos.editar`, issue #238): grava `Planejado`, `Realizado` ou `Cancelado` em todos os cadastros ativos do mesmo
  `eventoGrupoId`, sob o lock do passeio e com a `versao` do cadastro informado (409 se desatualizada). `Realizado` só a partir da
  data do passeio. Passeios existentes começam como `Planejado`, e um cadastro novo num passeio herda a situação dele. Cada
  mudança vai para `eventos_situacao_historico` por trigger, com responsável, IP e motivo. A situação não mexe em participantes
  nem em lançamentos e alimenta a taxa de conclusão do [Dashboard](#dashboard).
- **Estorno do participante** (`POST /api/Eventos/{id}/Participantes/{membroId}/Estorno`, corpo
  `{ "motivo", "versao" }`, `eventos.editar`): gera a devolução de tudo o que o membro ainda tem retido
  (`valorPago − devoluções já geradas`), sem mexer no valor do evento nem nos demais. `409` se não há nada a
  devolver; `404` se o membro não participa nem tem lançamento ativo no cadastro. Vale também para quem já
  foi removido e ainda tem pagamento ativo.
- **Baixa** (`POST /api/Lancamentos/{id}/Devolucao`, `financeiro.pagamentos.registrar`): o tesoureiro informa
  `dataPagamento` (até hoje) e `valorPago`, o valor efetivamente devolvido, de 0,01 até o valor esperado (acima
  disso, `400`). A `justificativa` é **obrigatória** quando o valor difere do esperado e **opcional** quando é
  igual; quando informada, precisa de pelo menos **3 caracteres sem contar os espaços** (`"a b"` não passa,
  `"abc"` passa), no máximo 255, página 1252. `PUT` corrige data, valor e justificativa com as mesmas regras
  (a justificativa enviada substitui a anterior). A baixa trava a linha do evento e muda a `versao`, como o
  pagamento.
- **Estorno concluído** = nada retido e todas as devoluções daquele pagamento baixadas (mesmo que o valor
  devolvido tenha sido menor, com justificativa). É o que libera a remoção de quem pagou antes da data do
  evento e a exclusão do cadastro.
- `"Pago"` histórico sem dados de pagamento não diz quanto entrou: a redução ou o estorno sobre ele dá `409`
  pedindo o registro do pagamento antes. Depois que uma devolução existe, o `valorPago` do pagamento de origem
  não pode mais ser corrigido (`409`); a data ainda pode.
- A rotina de vencimento marca como `Atrasado` uma devolução não baixada depois do vencimento, sem notificar
  (é uma `Saida`, não um débito do membro).

`GET /api/Eventos` traz `devolucoes` (id, membro, pagamento de origem, valor esperado, vencimento, status,
`valorDevolvido`, `dataDevolucao`, motivo e justificativa). `lancamentos` continua listando só as cobranças, e
um pagamento continua ali mesmo depois de o valor ser zerado ou o participante removido. Em `/api/Me/Eventos`,
o participante vê as próprias devoluções em `minhasDevolucoes`.

**Auditoria (`historico_eventos`).** Trigger `TR_eventos_AuditoriaExclusaoLogica` (`AFTER UPDATE`, só na
transição `Ativo 1 → 0`, várias linhas) grava snapshot completo (IDs, grupo/referência, título,
descrição, data, local, booleanos, valores, valor por membro, total, participantes e lançamentos em JSON;
participante sem lançamento aparece com `lancamentoId`, `valor` e `status` nulos), responsável, IP,
motivo e horário UTC do banco. A aplicação **nunca** insere nessa tabela (o usuário de runtime tem
`DENY` de escrita, como em `lancamentos_deletados`) e a trigger falha (`THROW 50011`) sem
`SESSION_CONTEXT`. Responsável = claims validadas; IP = `HttpContext.Connection.RemoteIpAddress`
(depois do middleware de proxies confiáveis; `X-Forwarded-For` nunca é lido à mão). O contexto é
limpo no `finally` na mesma conexão física e, se a limpeza falhar, o pool dessa conexão é descartado.

#### Itens adicionais por participante (issue #225)

`itensAdicionais` (opcional no POST e no PUT, devolvido em `GET /api/Eventos`, `GET /api/Eventos/{id}` e `/api/Me/Eventos`)
discrimina outros custos por participante além de transporte, alimentação e seguro:

```json
"itensAdicionais": [ { "titulo": "Inscrição", "valor": 30.00 }, { "titulo": "Material", "valor": 12.50 } ]
```

- Até 20 itens por cadastro; `titulo` de 1 a 100 caracteres depois do trim (espaços colapsados, página 1252) e `valor` > 0
  com no máximo 2 casas (`decimal(18,2)`). Erro de um item vem identificado pelo índice (`ItensAdicionais[1].Valor`) e nada é
  salvo. Cadastros antigos devolvem `itensAdicionais: []`.
- Os itens são **componentes da cobrança** de cada participante: entram no `valorPorMembro` (base R$ 100 + inscrição R$ 30
  + material R$ 12,50 = R$ 142,50; dois participantes sem ajuste = R$ 285 estimados) e **não** geram lançamento próprio.
- No PUT, **omitir** o campo preserva os itens atuais (clientes antigos continuam funcionando); `[]` remove todos; uma lista
  substitui todos, na ordem enviada. Renomear não muda o valor; mudar o valor ou remover um item recalcula o valor por membro
  e as cobranças em aberto uma única vez. Os itens substituídos ficam inativos em `evento_itens_adicionais` (histórico; a
  identidade de runtime não apaga linhas).
- Com lançamento `Pago`, valem as regras de custo da [#209](#devoluções-issue-209): renomear passa; aumentar, ou trocar a
  composição mantendo o total, dá `409`; reduzir gera devolução para quem pagou acima do novo valor. Cobranças ajustadas e
  isenções individuais (#223) são preservadas.
- Idempotência: os itens (título normalizado, valor e ordem) entram no hash da criação só quando existem, então o hash de
  operações sem itens continua o mesmo de antes.

#### Ajustes individuais, isenções e totais (issue #223)

A Tesouraria (`financeiro.lancamentos.editar`/`excluir`: inicialmente `ADM`, `DIR`, `DIRA` e `TES`; os demais
cargos recebem `403` também em chamadas diretas) atua sobre a cobrança de um participante pelo id do lançamento,
sem mudar o valor padrão do evento nem as cobranças dos demais:

- **Ajuste de valor** — `PUT /api/Lancamentos/{id}` com `{ "valor": 200.00 }` (> 0, no máximo 2 casas,
  `decimal(18,2)`; fora disso, `400`). A cobrança fica com `valorAjustado = true` enquanto o valor diferir do
  valor por membro; ajustar de volta ao valor padrão volta a acompanhar o evento. Edições posteriores do evento
  mudam vencimento e descrição da cobrança ajustada, mas não o valor; uma redução do evento com pagamento não
  gera devolução para ela; zerar o evento cancela as cobranças em aberto, ajustadas ou não.
- **Isenção** — `DELETE /api/Lancamentos/{id}` com `{ "motivo": "..." }` (1–255) em cobrança **sem nenhum
  pagamento**: a cobrança é desativada com auditoria do trigger (`lancamentos_deletados`, com responsável, IP e
  motivo), o membro continua inscrito (`evento_membros.Isento = 1`, `IsencaoLancamentoId`, `IsencaoMotivo`,
  `IsentoPorUsuarioId`, `IsentoEmUtc`; `LancamentoId` fica nulo) e aparece em `isencoes` do evento. Edições do
  evento, inclusive zerar e voltar a ter valor, **não recriam** a cobrança do isento. Remover e incluir o membro de
  novo cria uma participação nova, com cobrança.
- **Com pagamento registrado, inclusive parcial**, ajuste e isenção retornam `409` com
  `codigo = COBRANCA_EVENTO_COM_PAGAMENTO`; nenhum pagamento é apagado nem alterado. Para devolver o que foi
  pago, use o estorno do participante ou a redução do evento (#209).
- **Concorrência**: ajuste e isenção travam a linha do evento (mesma ordem de locks do pagamento e de
  `/api/Eventos`) e mudam a `versao`, então um PUT/DELETE do evento com a versão anterior recebe `409`. Entre
  pagamento e isenção da mesma cobrança só um vence: pagamento primeiro → isenção `409`; isenção primeiro →
  pagamento `404`.

Totais do cadastro em `EventoDto` (`decimal`, 2 casas, só deste cadastro, nunca do grupo inteiro):

```text
valorDevido(c)  = c.valorAjustado ? c.valor : min(c.valor, valorPorMembro)
totalEstimado   = Σ valorDevido(c)                         # cobranças ativas; isentas ficam de fora
totalPago       = Σ c.valorPago                            # pagamentos efetivos, inclusive parciais
valorAReceber   = Σ max(0, valorDevido(c) − c.valorPago)   # inclusive Atrasado; "Pago" histórico sem valorPago conta 0
totalDevolvido  = Σ valorDevolvido das devoluções baixadas  # saídas separadas: não abatem totalPago nem reabrem dívida
total           = totalEstimado
```

O `min` cobre o pagamento que ficou acima do valor por membro depois de uma redução (#209): o excedente sai
como devolução e o membro não volta a dever. Exemplo: dez cobranças de R$ 252 e a da Ana ajustada para R$ 200 →
`totalEstimado = 2468`; com R$ 80 pagos pela Ana → `totalPago = 80` e `valorAReceber = 2388`. Isentando a Ana em
vez de ajustar → dez membros, nove cobranças e `totalEstimado = 2268`. Cada item de `lancamentos` traz também
`valorPago` e `valorAjustado`, e `GET /api/Lancamentos` expõe `valorAjustado`.

**Lançamentos vinculados a evento** (`EventoId != null`): `PUT /api/Lancamentos/{id}` aceita mudar
`status` (exceto para `Pago`), `descricao` e, antes de qualquer pagamento, o `valor` (ajuste individual);
vencimento, finalidade, categoria e fluxo retornam `409` orientando o uso de `/api/Eventos`, e o `DELETE` de uma
cobrança sem pagamento é a isenção individual. Uma **devolução** (`lancamentoOrigemId` preenchido) não muda por
`PUT /api/Lancamentos/{id}` nem por `/Pagamento` (`409`): a baixa é em `/api/Lancamentos/{id}/Devolucao`. O pagamento é registrado por `POST /api/Lancamentos/{id}/Pagamento`,
que também atualiza a linha do evento (muda a `versao`). As exceções de eventos (finalidade nula, valor zero, data
passada no mês) **não** se aplicam a `POST /api/Lancamentos/Registrar`. `Lancamento.Finalidade` e
`lancamentos_deletados.Finalidade` agora aceitam `NULL`; ambos ganharam `EventoId`.

**Migration `AddEventos`** (incremental, sem reescrever migrations aplicadas): cria `eventos`,
`evento_membros`, `eventos_operacoes` e `historico_eventos`, índices (`Ativo+DataEvento`,
`EventoGrupoId`, `EventoReferenciaId`, `Lancamentos.EventoId`, participantes, índice único filtrado),
constraints (`CK_eventos_*`: não negativos, valores normalizados e soma exata, grupo coerente; FK
composta `evento_membros(EventoId, EventoGrupoId)`), recria `TR_Lancamentos_AuditoriaExclusaoLogica`
(copia `EventoId`, aceita `Finalidade` nula) e cria o trigger de eventos. `Down` é reversível
(lançamentos de evento voltam com `Finalidade = ''`). Aplicação pelo startup como as demais; nenhuma
variável de ambiente, porta ou credencial nova.

**Migration `AddEventosTituloDescricaoSemCobranca`** (incremental): adiciona `eventos.Titulo`
(`varchar(150)`, obrigatório) e `eventos.Descricao` (`varchar(2000)`, opcional), e as mesmas colunas
(opcionais) em `historico_eventos`; torna `evento_membros.LancamentoId` opcional; recria
`TR_eventos_AuditoriaExclusaoLogica` com título, descrição e `LEFT JOIN` nos lançamentos. Eventos
existentes recebem o próprio local como título (os primeiros 150 caracteres), o mesmo texto que já
aparece na descrição dos lançamentos deles; exclusões já auditadas ficam com título e descrição nulos.
O `Down` remove título e descrição e é recusado (`THROW 50196`) enquanto houver participante sem
lançamento, para não inventar cobrança.

**Migration `AddDevolucoesEvento`** (issue #209, incremental): adiciona em `Lancamentos` as colunas
`LancamentoOrigemId` (FK para o próprio `Lancamentos`, índice filtrado), `DevolucaoMotivo` e
`DevolucaoJustificativa` (`varchar(255)`), com `CK_Lancamentos_Devolucao`: só uma `Saida` de membro ligada a
evento, com motivo, pode ser devolução, e a justificativa só existe depois da baixa. `CK_notificacoes_Tipo`
passa a aceitar `5` (`DevolucaoEvento`). Nenhuma linha existente muda. O `Down` é recusado
(`THROW 50209`) enquanto houver devolução gravada.

**Migration `AddAjusteIsencaoCobrancasEvento`** (issue #223, incremental): adiciona `Lancamentos.ValorAjustado`
(`bit`, padrão `0`, com `CK_Lancamentos_ValorAjustado`: só cobrança de evento, de entrada e que não é devolução) e,
em `evento_membros`, `Isento` (`bit`, padrão `0`), `IsencaoLancamentoId` (FK para `Lancamentos`, índice filtrado),
`IsencaoMotivo` (`varchar(255)`), `IsentoPorUsuarioId` (FK para `Usuarios`) e `IsentoEmUtc`, com
`CK_evento_membros_Isencao` (isento sem cobrança ativa e com todos os dados da isenção; não isento sem nenhum).
Nenhuma linha existente muda. O `Down` é recusado (`THROW 50223`) enquanto houver cobrança ajustada ou isenta.

**Migration `AddEventosItensAdicionais`** (issue #225, incremental): cria `evento_itens_adicionais` (`EventoId` FK,
`Ordem`, `Titulo` `varchar(100)`, `Valor` `decimal(18,2)` com `CK_evento_itens_adicionais_Valor` > 0, `Ativo`,
`CriadoEmUtc`, `DesativadoEmUtc`; índice único filtrado `EventoId + Ordem` entre os ativos) e adiciona
`eventos.ItensAdicionaisValor` (`decimal(18,2)`, padrão `0`). `CK_eventos_valores_normalizados` passa a exigir
`ValorPorMembro = TransporteValor + AlimentacaoValor + SeguroObrigatorio + ItensAdicionaisValor`. Nenhuma linha
existente muda. O `Down` é recusado (`THROW 50225`) enquanto houver item adicional gravado.

**Frontend (issue #57).** Use `GET /api/Membros` (id, nome e cargo, disponível também ao Tesoureiro) para os IDs; envie `membros` como GUID ou array;
guarde `versao`; gere um `Idempotency-Key` novo por tentativa de cadastro e reutilize-o apenas em
retentativas da mesma tentativa; aplique `dataMinimaCadastro` no seletor de data do cadastro.

## Dashboard

`GET /api/Dashboard[?dataInicial=yyyy-MM-dd&dataFinal=yyyy-MM-dd]` devolve, numa resposta só, os
indicadores do clube. Permissão `dashboard.consultar` (inicialmente `ADM`, `DIR`, `DIRA`, `SEC`, `TES`): sem token `401`, outro
cargo `403`, filtros inválidos `400`. O bloco `financeiro` só é calculado e enviado para quem também
tem `dashboard.financeiro.consultar` (inicialmente `ADM`, `DIR`, `DIRA`, `TES`); para o Secretário vem `"financeiro": null`, com
os demais indicadores iguais.

```json
{
  "periodo": { "dataInicial": "2026-10-01", "dataFinal": "2026-10-31" },
  "financeiro": { "saldo": 1500.00, "entradas": 2500.00, "saidas": 1000.00 },
  "desbravadores": { "quantidadeAtivos": 45 },
  "proximosEventos": [
    {
      "eventoGrupoId": "6f0c…",
      "eventoIds": ["6f0c…", "a91d…"],
      "data": "2026-11-10",
      "titulo": "Acampamento de primavera",
      "local": "Acampamento",
      "quantidadeParticipantes": 30
    }
  ],
  "atividadesPlanejadas": { "dataInicial": "2026-11-05", "dataFinal": "2026-12-04", "quantidade": 12 },
  "atividadesRecentes": [
    {
      "eventoGrupoId": "b27e…",
      "eventoIds": ["b27e…"],
      "data": "2026-11-01",
      "titulo": "Trilha da serra",
      "local": "Parque estadual",
      "quantidadeParticipantes": 18
    }
  ]
}
```

**Período.** Sem parâmetros: o mês atual no fuso do clube (`Clube:FusoHorario`, a mesma referência
de `DataCivil`). Com filtro, `dataInicial` e `dataFinal` são obrigatórias juntas, estritamente no
formato `yyyy-MM-dd`, inclusivas, com `dataInicial <= dataFinal` e no máximo 366 dias (mesmo limite
de `/api/Eventos`). O período afeta **somente** o financeiro.

**Financeiro.** Soma, no banco, o `valorPago` dos lançamentos ativos com status `Pago` e
`dataPagamento` dentro do período: `entradas` (`TipoFluxo = Entrada`), `saidas` (`Saida`) e
`saldo = entradas − saidas`. Não entram pendentes, atrasados, "Pago" históricos sem dados de
pagamento, lançamentos excluídos logicamente nem pagamentos fora do período. O valor previsto
(`valor`) nunca é somado. Valores em `decimal(18,2)`, sem arredondamento. Índice filtrado
`IX_Lancamentos_DataPagamento` atende a consulta.

**Desbravadores.** Total atual de usuários **ativos** com o cargo Desbravador (`Cargos.Role = 'DS'`).
Gestão (`ADM`, `DIR`, `DIRA`, `SEC`, `TES`), demais cargos (conselheiros, instrutores, cargos de
unidade etc.) e usuários inativos não contam. Não depende do período.

**Próximos eventos.** Até 5 passeios com data igual ou posterior a hoje (fuso do clube), em ordem de
data. Os cadastros de um mesmo passeio (`EventoGrupoId`, criados com `eventoReferenciaId`) aparecem
uma única vez, com `eventoIds` dos cadastros ativos e `quantidadeParticipantes` somando os
participantes ativos de todos eles. Cadastros excluídos logicamente e eventos passados não aparecem.
Não depende do período.

**Atividades (issue #195).** No painel, atividade é o passeio cadastrado em `/api/Eventos` (um `EventoGrupoId`).
Os dois blocos usam só cadastros ativos, contam cada passeio uma vez e não dependem do período financeiro.

- `atividadesPlanejadas`: quantidade de passeios com algum cadastro ativo de hoje até hoje + 29 dias (30 dias civis,
  limites inclusivos, fuso do clube). `dataInicial` e `dataFinal` informam a janela aplicada. Não tem limite: passeios
  além dos 5 de `proximosEventos` também contam.
- `atividadesRecentes`: até 5 passeios com cadastro ativo nos 30 dias civis anteriores a hoje (de hoje − 30 a hoje − 1).
  Hoje fica em `proximosEventos`. `data` é a data mais recente do passeio dentro da janela. A ordem é estável: data
  decrescente, depois `local` e `eventoGrupoId`. Os demais campos seguem a regra de `proximosEventos`.

`titulo` (também em `proximosEventos`) vem dos cadastros ativos do passeio, o primeiro em ordem alfabética quando
divergem; data e local já são iguais entre os cadastros de um passeio. Cada item traz `situacao` (`Planejado`,
`Realizado` ou `Cancelado`), a situação operacional do passeio (issue #238). O status dos lançamentos do evento é dado
financeiro e não entra aqui.

**Taxa de conclusão.** `taxaConclusao` (issue #238) considera os passeios (cada `eventoGrupoId` uma vez) com cadastro
ativo e data no `periodo` do Dashboard: `taxa` = realizados ÷ (realizados + cancelados), de 0 a 1 com quatro casas, além
de `realizados`, `cancelados` e `planejados`. Planejados não entram na conta. Sem passeio realizado nem cancelado no
período, `taxa` é `null`. A situação é registrada em `PUT /api/Eventos/{id}/Situacao` (ver [Eventos](#eventos)).

## Tesouraria

`GET /api/Tesouraria/Resumo` (issues #190, #197, #198, #199 e #200) alimenta a tela da Tesouraria. Permissão `financeiro.tesouraria.consultar`
(inicialmente `ADM`, `DIR`, `DIRA`, `TES`): sem token `401`, outro cargo (inclusive o Secretário) `403`. Não recebe parâmetros.

```json
{
  "saldoEmCaixa": 1350.00,
  "receitaMes": 210.00,
  "despesasMes": 280.00,
  "mensalidadesPendentes": 7,
  "receitasDespesas": [
    { "ano": 2026, "mes": 6, "entradas": 0.00, "saidas": 0.00 },
    { "ano": 2026, "mes": 7, "entradas": 390.00, "saidas": 220.00 },
    { "ano": 2026, "mes": 8, "entradas": 280.00, "saidas": 90.00 },
    { "ano": 2026, "mes": 9, "entradas": 220.00, "saidas": 120.00 },
    { "ano": 2026, "mes": 10, "entradas": 290.00, "saidas": 100.00 },
    { "ano": 2026, "mes": 11, "entradas": 210.00, "saidas": 280.00 }
  ]
}
```

**Receitas × Despesas.** `receitasDespesas` traz sempre seis competências (`ano`, `mes` de 1 a 12) em ordem
cronológica: os cinco meses anteriores e o mês atual no fuso do clube (`Clube:FusoHorario`), atravessando a virada
do ano quando for o caso. Mês sem movimento vem com `entradas` e `saidas` zero. Cada competência soma o `valorPago`
dos lançamentos ativos com status `Pago` e `dataPagamento` no mês, separado por `tipoFluxo`, com a mesma regra do
financeiro do [Dashboard](#dashboard) (`PagamentosRegistrados`): pendentes, atrasados, excluídos e "Pago" históricos
sem data ou valor de pagamento não entram. Por isso o mês atual coincide com `entradas` e `saidas` de
`GET /api/Dashboard` sem parâmetros.

**Saldo em caixa.** `saldoEmCaixa` é o saldo acumulado de todo o histórico até hoje no fuso do clube: a soma do
`valorPago` das entradas menos a soma do `valorPago` das saídas, com a mesma regra de pagamentos registrados
(lançamentos ativos, status `Pago`, `dataPagamento` e `valorPago` preenchidos). Pagamentos de qualquer mês entram,
inclusive anteriores às seis competências de `receitasDespesas`. Pendências, atrasos, excluídos e "Pago" históricos sem
data ou valor de pagamento ficam de fora: esses só passam a contar depois de regularizados por
`POST /api/Lancamentos/{id}/Pagamento`. O valor pode ser negativo e é zero sem movimentação.

**Saldo de abertura (issue #239).** Quando o clube já tinha dinheiro (ou dívida) antes de usar o sistema, a Tesouraria
registra um saldo de abertura único, com `valor` (pode ser negativo) e `dataReferencia` (não futura), em
`PUT /api/Tesouraria/SaldoAbertura` (`financeiro.pagamentos.registrar`). O primeiro registro vai sem `versao` (201). A
correção exige a `versao` da consulta e uma `justificativa` (200); `409` se a versão estiver desatualizada ou se o estado
não corresponder (versão sem saldo, saldo sem versão). Com o saldo registrado, `saldoEmCaixa` = saldo de abertura +
pagamentos com `dataPagamento` a partir da data de referência (inclusive). Sem ele, o cálculo é o de todo o histórico.
O saldo de abertura não é lançamento: `receitaMes`, `despesasMes`, `receitasDespesas` e o financeiro do Dashboard não
mudam. `GET /api/Tesouraria/SaldoAbertura` (404 sem registro) e `GET /api/Tesouraria/SaldoAbertura/Historico`
(`financeiro.tesouraria.consultar`) mostram o saldo e cada registro ou correção, com valor e data anteriores, responsável
e justificativa, gravados por trigger em `tesouraria_saldo_abertura_historico`.

**Receita do mês.** `receitaMes` é o total das entradas pagas no mês civil atual do clube, do dia 1 até o fim do mês:
soma o `valorPago` (o valor efetivamente recebido, não o previsto) dos lançamentos ativos com `tipoFluxo` `Entrada`,
status `Pago` e `dataPagamento` no mês. Saídas, outros meses, excluídos, pendências e "Pago" históricos sem data ou valor
de pagamento não entram, e o valor é zero em mês sem receitas. É o mesmo número de `entradas` na última competência de
`receitasDespesas` e de `financeiro.entradas` em `GET /api/Dashboard` sem parâmetros. A virada do mês segue o fuso do
clube, não o UTC.

**Despesas do mês.** `despesasMes` é o total das saídas pagas no mês civil atual do clube, do dia 1 até o fim do mês:
soma o `valorPago` (o valor efetivamente pago, não o previsto) dos lançamentos ativos com `tipoFluxo` `Saida`, status
`Pago` e `dataPagamento` no mês. Entradas, outros meses, excluídos, despesas em aberto e "Pago" históricos sem data ou
valor de pagamento não entram, e o valor é zero em mês sem despesas. É o mesmo número de `saidas` na última competência
de `receitasDespesas` e de `financeiro.saidas` em `GET /api/Dashboard` sem parâmetros. A virada do mês segue o fuso do
clube, não o UTC.

**Mensalidades pendentes.** `mensalidadesPendentes` é a quantidade de lançamentos ativos de `Entrada` com finalidade
`Mensalidade` e status `Pendente` ou `Atrasado`, de qualquer vencimento (passado, atual ou futuro). A contagem é por
lançamento: duas mensalidades em aberto do mesmo membro contam duas. A mensalidade continua contada quando a rotina da
[issue #184](#atualização-automática-para-atrasado-issue-184) a marca como `Atrasado` e sai da contagem quando o pagamento
é registrado (inclusive parcial, que deixa o status `Pago`) ou quando é excluída. Saídas e outras finalidades não
entram, e o valor é zero sem mensalidades em aberto. Mensalidades de membros desativados continuam contando enquanto o
lançamento estiver ativo.

### Rateio por item, recebimentos e caixa por movimentação (issues #250 a #254)

**Rateio por item (#250).** `POST /api/Eventos` com `custos` cria um evento rateado (`modalidadeCobranca: "RateioPorItem"`). Nesse modo
`transporte`, `alimentacao`, `seguroObrigatorio` e `itensAdicionais` ficam de fora, e cada custo vira um item com identidade estável (`id`):

```json
{
  "titulo": "Acampamento", "dataEvento": "2026-12-20", "local": "Sítio",
  "membros": ["<membroId>", "..."],
  "visitantes": [{ "nome": "Ana Visitante", "cpf": "12345678909" }],
  "custos": [
    { "titulo": "Transporte", "modalidade": "TotalFixo", "valor": 1000.00 },
    { "titulo": "Alimentação", "modalidade": "TotalFixo", "valor": 1000.00 },
    { "titulo": "Seguro", "modalidade": "PorParticipante", "valor": 5.00 }
  ]
}
```

- `TotalFixo` divide o valor entre os elegíveis e preserva os valores fixados individualmente. Os centavos que sobram vão, um a um, para
  os primeiros participantes em ordem crescente de id (membroId ou visitanteId). Exemplo: R$ 1.000 entre nove dá 8 × 111,11 + 1 × 111,12.
- `PorParticipante` cobra o valor de cada elegível.
- Cada participante tem uma parcela por item (`evento_parcelas`: elegibilidade, valor fixado e valor vigente) e uma única cobrança, que
  soma as parcelas e os adicionais dele.
- O PUT recebe `custos` com o `id` de cada item que continua. Item sem `id` é novo; item que não vier é removido (recusado se tiver
  despesa vinculada).
- `POST /api/Eventos/{id}/Previa` recebe o mesmo corpo do PUT. Ela executa a alteração no banco, desfaz a transação e devolve `versao`,
  os indicadores de antes, o evento como ficaria e o impacto em cada cobrança. A confirmação é o PUT com essa versão; se o evento mudou
  nesse meio-tempo, o PUT dá 409.
- `409 EVENTO_ITEM_SEM_ELEGIVEIS`: item de total fixo sem elegível para absorver o valor.
- `409 EVENTO_ITEM_FIXADOS_EXCEDEM_TOTAL`: os valores fixados passam do total do item.
- Eventos anteriores (`PorMembro`) seguem como estavam e não são convertidos.

**Ajuste individual, adicionais e visitantes (#251).**

- `POST .../Participantes/{participanteId}/Ajuste/Previa` mostra o ajuste sem gravar; `PUT .../Ajuste` (com `versao`) confirma.
  O `participanteId` é o membroId ou o visitanteId.
- Corpo: `motivo`, `itens: [{ itemId, elegivel, valorFixado }]` e `extras: [{ id?, titulo, valor }]`, que substitui os adicionais do
  participante.
- Só a redistribuição de itens de total fixo alcança os demais. O adicional exclusivo soma só na cobrança do participante e não entra no
  custo do evento.
- Exemplo: Ana com transporte zerado, alimentação de R$ 100 e inscrição de R$ 50 deve R$ 150. O custo do evento continua R$ 2.000 e a
  cobrança total passa a R$ 2.050.
- Visitante não tem cargo nem login. O CPF reaproveita o cadastro: um visitante já cadastrado ou, se o CPF for de um membro ativo, o
  próprio membro. `GET /api/Eventos/Visitantes?busca=` lista os cadastros com o CPF mascarado.
- Se a cobrança cair abaixo do já recebido, o excedente aparece como `credito`. `POST .../Credito/Devolucao` gera a devolução, no fluxo
  da #209.

**Recebimentos sucessivos (#252).**

- `POST /api/Lancamentos/{id}/Recebimentos` exige o header `Idempotency-Key` e recebe `{ data, valor, itens?: [{ itemId | extraId, valor }] }`.
- Vale para cobranças de Entrada avulsas e de evento rateado. Sem `itens`, o valor preenche os itens na ordem.
- A cobrança fica Pendente ou Atrasada até quitar; ao quitar, passa a Pago com `dataPagamento` na data da quitação.
- Reenvio com a mesma chave dá 200 e não duplica o caixa. A mesma chave com outros dados dá 409.
- `GET .../Recebimentos` traz o histórico (inclusive os estornados), o saldo, o crédito e a situação de cada item (`EmAberto`, `Parcial`
  ou `Quitado`).
- `POST .../Recebimentos/{recebimentoId}/Estorno` corrige um lançamento errado e mantém o histórico.
- A migração copia uma única vez cada pagamento que tem data e valor para `movimentacoes_caixa`. O "Pago" antigo sem dados continua sem
  movimentação e aparece com `pagamentoSemDados: true`.

**Despesas de fornecedores (#253).**

- `POST /api/Lancamentos/Registrar` com `tipoFluxo: "Saída"` aceita `favorecido` (sem cadastro de membro), `eventoId` e `eventoItemId`.
- Também aceita `pagamento: { dataPagamento, valorPago }`, para uma conta já paga no cadastro.
- A baixa usa o `POST /api/Lancamentos/{id}/Pagamento` atual. Com `Idempotency-Key`, o reenvio não repete a saída.
- No evento, cada custo mostra três valores: o previsto (`custo`), o compromisso assumido (`compromissado`) e o que já foi pago (`pago`).
  As cobranças dos participantes não mudam.

**Caixa por movimentação (#254).** Tesouraria e Dashboard somam as movimentações ativas, cada uma na sua data efetiva: o primeiro Pix
entra no mês em que foi recebido. Lançamentos sem nenhuma movimentação (anteriores à migração) continuam contando pelo pagamento
gravado neles, então cada valor entra uma única vez e os totais históricos são os mesmos antes e depois da migração. Os contratos
ganharam estes campos:

- `GET /api/Tesouraria/Resumo`: `saldoAReceber` e `saldoAPagar`.
- `EventoDto.indicadores`: `custo`, `totalCobrado`, `recebido`, `saldoAReceber`, `devolvido`, `aguardandoDevolucao`,
  `despesasCompromissadas`, `despesasPagas` e `saldoAPagar`, além de `custos`, `participantes` e `despesas`.
- `GET /api/Me/Eventos`: `minhaCobranca` passa a ter `recebido`, `saldo`, `credito`, `itens`, `extras` e `recebimentos`, só do próprio
  participante.

Com custo de R$ 2.000, cobrança de R$ 2.050 e um primeiro Pix de R$ 50, o saldo a receber é R$ 2.000.

## Perfis e autoatendimento (issue #127)

Cada cargo acessa só o que corresponde à sua responsabilidade; a matriz completa por endpoint, a hierarquia de cargos
e as pendências estão em [`docs/authentication-security.md`](docs/authentication-security.md#perfis-e-matriz-de-acesso-31-127).
Resumo: ADM, DIR e DIRA acessam todos os módulos de negócio (exceção: só ADM gerencia usuários ADM); SEC cuida de
cadastros e eventos, sem financeiro; TES cuida do financeiro e das operações de evento, sem cadastros nem cargos;
qualquer cargo ativo (inclusive DS) usa o próprio autoatendimento e as próprias notificações.

| Método | Rota | Resultado |
|---|---|---|
| `GET` | `/api/Me` | `200` dados do próprio usuário (`fotoUrl` em `/api/Me/foto`) |
| `PUT` | `/api/Me` | `200` com os dados atualizados; `400` campo inválido ou não aceito; `409` CPF de outro usuário; `503` ViaCEP |
| `GET` / `PUT` / `DELETE` | `/api/Me/foto` | mesma regra e respostas de `/api/Usuarios/{id}/foto` |
| `POST` | `/api/Me/Email/Solicitacao` | `202` troca pendente; códigos enviados ao e-mail atual e ao novo; `400` senha incorreta ou e-mail igual; `409` e-mail de outro usuário; `429`; `503` sem provedor de e-mail ([detalhes](docs/senhas.md#troca-do-próprio-e-mail-issue-196)) |
| `GET` / `DELETE` | `/api/Me/Email/Solicitacao` | `200` troca pendente (e-mail mascarado) / `204` cancelada; `404` sem pendente |
| `POST` | `/api/Me/Email/Confirmacao` | `204` e-mail trocado e sessões revogadas; `400` códigos inválidos, vencidos ou esgotados; `404`; `409` |
| `GET` | `/api/Me/Eventos` | `200` `{ items }`: eventos de que participa, passados e futuros |
| `GET` | `/api/Me/Eventos/{id}` | `200` / `404` (inexistente, excluído, alheio ou removido: mesma resposta) |
| `GET` | `/api/Membros` | `200` `[{ id, nome, cargo, role }]` dos ativos (ADM, DIR, DIRA, SEC, TES) |

```http
PUT /api/Me
Authorization: Bearer SEU_TOKEN
Content-Type: application/json

{ "telefone": "(11) 98765-4321", "endereco": { "cep": "04382-160", "numero": "12" }, "doencasAlergias": "Asma leve" }
```

Campos aceitos: `cpf`, `dataNascimento`, `telefone`, `rg`, `ehCin`, `dataExpiracao`, `tipoSanguineo`,
`doencasAlergias`, `endereco` e os quatro campos do responsável, com as regras e a semântica de omissão do
`PUT /api/Usuarios/{id}` (omitido mantém; `null` remove). Nome, e-mail de login, cargo, senha e situação não
mudam por aqui: um corpo com `cargoId`, `nome`, `email`, `senha`, `ativo` ou qualquer outra propriedade recebe

```json
{ "status": 400, "errors": { "$.cargoId": ["Campo não aceito nesta operação."] } }
```

e nada é gravado. A alteração é auditada em `_usuarios_hist` com o próprio usuário como responsável.

```http
GET /api/Me/Eventos/6f0c…            (eventoId recebido na notificação EventoCadastrado)

200 { "id": "6f0c…", "titulo": "Acampamento de primavera", "descricao": null,
      "dataEvento": "2026-11-10", "local": "Acampamento",
      "transporte": { "valor": 10.00, "ehGratis": false }, "alimentacao": { "individual": false, "valor": 8.00 },
      "seguroObrigatorio": 2.00, "itensAdicionais": [ { "titulo": "Inscrição", "valor": 5.00 } ], "valorPorMembro": 25.00,
      "minhaCobranca": { "valor": 25.00, "vencimento": "2026-11-10", "status": "Pago" },
      "minhasDevolucoes": [
        { "valor": 10.00, "vencimento": "2026-11-03", "status": "Pago", "valorDevolvido": 7.00,
          "dataDevolucao": "2026-11-04", "justificativa": "devolvido em espécie" },
        { "valor": 8.00, "vencimento": "2026-11-05", "status": "Pendente", "valorDevolvido": null,
          "dataDevolucao": null, "justificativa": null } ] }
```

Contrato do participante (issues #209, #225 e #227), igual em `GET /api/Me/Eventos` (cada item de `items`) e em
`GET /api/Me/Eventos/{id}`:

- `titulo` sempre preenchido; `descricao` nula quando o cadastro não tem descrição. `itensAdicionais` é `[]` em eventos sem itens.
- `minhaCobranca` é nula quando o evento não tem valor a pagar ou quando a cobrança do membro foi isenta (#223).
- `minhasDevolucoes` traz **só** as devoluções do próprio membro naquele cadastro, uma por linha, ordenadas por vencimento;
  `[]` quando não há nenhuma (inclusive em eventos antigos). `valor` é o valor esperado; `valorDevolvido`, `dataDevolucao`
  e `justificativa` ficam nulos até a baixa. `status` é `Pendente`, `Pago` ou `Atrasado` (texto); uma devolução pendente
  nunca aparece como paga, e uma baixa parcial mostra o valor efetivo em `valorDevolvido`.
- Datas são civis (`yyyy-MM-dd`) e valores são `decimal` com 2 casas.
- Cada devolução gera uma notificação `DevolucaoEvento` em pt-BR (texto do backend, com `eventoId` e `lancamentoId`),
  listada em `/api/Notificacoes`, contada em `naoLidas` e publicada no hub SignalR (ver [`docs/notificacoes.md`](docs/notificacoes.md)).

**Impacto para os consumidores.** SEC deixa de acessar `/api/Lancamentos` (inclusive pagamentos) e recebe
`"financeiro": null` no dashboard; TES deixa de acessar `/api/Usuarios` (inclusive fotos de terceiros) e
`/api/Cargos` e passa a usar `GET /api/Membros` nos seletores de membros; SEC só atribui ou gerencia cargos sem
acesso de gestão (`403` para DIR, DIRA, SEC e TES); `GET /api/Cep/{cep}` passa a valer para qualquer cargo ativo; o
`DashboardResponse.financeiro` passa a ser anulável. Os demais contratos (payloads, idempotência, versões e códigos)
não mudaram.

## Classes, liderança e especialidades (issue #125)

Acompanhamento individual da formação de cada membro (inclusive diretoria e adultos): catálogo fixo das 15 classes
(enum `ClasseDesbravador`, sem CRUD), catálogo administrável de especialidades, revisões imutáveis dos requisitos
(grupos "todos", "escolher uma" e "N entre as opções", e exigência de especialidades como evidência), progresso por
requisito, conclusão separada da investidura/entrega, regras e validações externas da liderança, registros históricos,
cancelamento, retomada e reabertura auditados. O contrato completo, com regras de cálculo, filtros e limitações, está em
[`docs/formacao.md`](docs/formacao.md); a decisão, no [ADR-0014](docs/architecture/adr/0014-acompanhar-formacao-com-catalogo-fixo-e-revisoes-imutaveis.md).

| Rotas | Quem |
|---|---|
| `GET /api/Classes…`, `GET /api/Especialidades…`, `GET /api/RevisoesRequisitos/{id}` | qualquer cargo ativo (rascunhos só para quem gerencia) |
| `GET /api/Me/Formacao`, `/api/Me/Formacao/Classes/{id}`, `/api/Me/Formacao/Especialidades/{id}` | qualquer cargo ativo, só a própria formação |
| escrita de especialidades e revisões; `/api/Formacao/Classes…`, `/api/Formacao/Especialidades…`, `/api/Formacao/Membros/{id}`, `/api/Formacao/Relatorios/Participantes` | `formacao.gestao.consultar` (leitura), `formacao.gerenciar` (escrita), `formacao.revisoes.administrar` (revisões): inicialmente ADM, DIR, DIRA, SEC |

Tesoureiro, instrutor e demais cargos só consultam os catálogos e a própria formação. A migration
`AddFormacaoClassesEspecialidades` cria as tabelas e os triggers de histórico (`formacao_historico`, tabela de auditoria
só com `SELECT` para o runtime) sem alterar dados existentes. Não há carga inicial de especialidades nem de cartões de
requisitos: o clube os cadastra a partir da fonte oficial, como explicado nas limitações do documento.

## Patrimônio e lista de desejos do almoxarifado (issue #126)

Gestão patrimonial do clube e lista de desejos do almoxarifado:
- cadastro de bens físicos com tombo gerado pelo sistema, incluindo bens sem valor comercial e acervo antigo com
  data de aquisição desconhecida;
- empréstimos com atraso calculado, devoluções, perda ou furto, manutenção, baixa justificada e exclusão lógica;
- histórico por trigger, relatórios em JSON e CSV, e inventário imutável com registro posterior da votação da Comissão;
- necessidades de aquisição com três níveis de urgência e atendimentos parciais idempotentes, que criam ou vinculam
  os bens recebidos.

Nada disso gera lançamento financeiro nem altera o dashboard. O contrato completo está em
[`docs/almoxarifado.md`](docs/almoxarifado.md) e a decisão, no
[ADR-0015](docs/architecture/adr/0015-gerir-patrimonio-e-lista-de-desejos-com-auditoria-por-trigger.md).

| Rotas | Quem |
|---|---|
| `GET /api/Almoxarifado/…` (bens, empréstimos, inventários, desejos, históricos, relatórios, CSV, enums, responsáveis) | `almoxarifado.consultar`: inicialmente os cargos semeados exceto DS, e o responsável designado |
| escrita em `/api/Almoxarifado/Bens…`, `Emprestimos…`, `Manutencoes…`, `Inventarios…`, `Desejos…` | `almoxarifado.gerenciar`: inicialmente ADM, DIR, DIRA, SEC, ALM, e o responsável designado |
| `POST /api/Almoxarifado/Responsaveis…` (designar/revogar) | `almoxarifado.responsaveis.designar`: inicialmente ADM, DIR, DIRA, SEC |

A migration `AddAlmoxarifadoPatrimonio` cria dez tabelas, os triggers de histórico (`almoxarifado_historico`, tabela de
auditoria só com `SELECT` para o runtime) e os triggers de imutabilidade do inventário. Ela só altera dados numa
instalação já semeada sem o cargo `ALM`: nesse caso, cria o cargo `Almoxarife` (`ALM`). Nenhuma variável de ambiente
nova.

## Notificações (issue #130)

Cada usuário autenticado (inclusive desbravadores) consulta e marca como lidas **as próprias**
notificações. A leitura é individual e fica gravada no banco. Avisos em tempo real chegam pelo hub
SignalR `/hubs/notificacoes`. O contrato completo para o frontend (rotas, payloads, sequência de
conexão e reconexão, deduplicação) está em [`docs/notificacoes.md`](docs/notificacoes.md).

| Método | Rota | Resultado |
|---|---|---|
| `GET` | `/api/Notificacoes/Pendentes?pageSize=20&cursor=...` | `200` `{ items, naoLidas, pageSize, proximoCursor }`, só não lidas, da mais recente para a mais antiga |
| `GET` | `/api/Notificacoes?filtro=Todas&pageSize=20&cursor=...` | `200` `{ items, filtro, naoLidas, pageSize, proximoCursor }`, histórico com lidas e não lidas (`filtro`: `Todas`, `Lidas` ou `NaoLidas`), mesma ordem e cursor de `/Pendentes` (issue #194) |
| `POST` | `/api/Notificacoes/{id}/Leitura` | `200` `{ notificacao, naoLidas }`, idempotente (preserva a 1ª data); `404` se não for do usuário |
| `POST` | `/api/Notificacoes/Leitura/Todas` | `200` `{ marcadas, naoLidas, limiteUtc }`, marca de uma vez todas as pendências criadas até o início da ação (botão Limpar); repetir preserva as datas (issue #192) |

Gatilhos desta versão, gravados na mesma transação do cadastro:

- débito individual (`POST /api/Lancamentos/Registrar`, `Entrada`) notifica o membro do lançamento;
- débito geral (`aplicarATodosOsMembros`, `Entrada`) notifica cada usuário que recebeu um lançamento,
  cada um com a própria notificação;
- novo cadastro de evento (`POST /api/Eventos`) notifica cada participante uma vez, com o valor do
  lançamento do evento (sem uma segunda notificação de débito);
- devolução de evento (redução do valor com pagamento, ou estorno do participante, issue #209) notifica o
  membro: "Seu valor de R$ X referente ao evento {título} será devolvido." É a primeira notificação com texto
  em arquivo de recurso (`Resources/NotificacoesTextos.resx`, neutro pt-BR).

`Saida` não é cobrança ao membro e não notifica. Reenvios idempotentes e concorrência não duplicam
notificações (índice único `UX_notificacoes_destinatario_origem`). O aviso em tempo real é gravado na
própria linha da notificação (outbox) e emitido depois do commit pelo `PublicadorAvisosNotificacoes`,
com nova tentativa e retomada após reinício. A API REST é a fonte da verdade. Limitações (uma instância,
IIS) e o runtime mínimo (ASP.NET Core 10.0.13, garantido pelo `Dockerfile` e pelo deploy Windows) estão
no documento.

## Auditoria HTTP (issue #158)

A API grava na tabela `auditoria_http` uma linha por chamada HTTP que chega ao pipeline: sucesso,
redirecionamento, validação, 401, 403, 404, 429, exceções, health checks, Swagger e o HTTP do hub
SignalR. Não há amostragem. O login (`/api/Auth/login`) fica totalmente fora. Cada linha traz a URL, o
método, o status, a duração, o IP observado depois do proxy confiável, o id do usuário autenticado (ou
`ANONIMO`), o trace, os cabeçalhos permitidos, os corpos e a exceção.

Tudo é sanitizado antes de sair da memória da requisição, por uma lista explícita de campos revisados.
CPF, e-mail, telefone, dados de responsáveis, RG, saúde, endereço, fotos, arquivos, senhas, tokens e
cookies nunca são gravados, nem em caminho, query, cabeçalho, corpo ou exceção. As rotas de credenciais
gravam só metadados.

Os registros passam por um diário em disco antes do banco. Por isso sobrevivem a banco fora do ar, a
reinício e ao rollback do negócio, sem duplicar. A tabela só aceita inserção.

O guia completo está em [`docs/auditoria-http.md`](docs/auditoria-http.md): política de sanitização,
estados de captura, limites de cobertura, garantia de entrega, configuração (`AuditoriaHttp:*`, todas
opcionais), custos e consultas. A decisão está no
[ADR-0016](docs/architecture/adr/0016-auditar-chamadas-http-com-diario-em-disco-e-politica-de-campos-revisados.md).

## Banco de dados e migrations

Migrations são aplicadas incrementalmente no startup.

`AddLancamentosPagamento` (issue #129) adiciona a `Lancamentos` e `lancamentos_deletados` as colunas
nulas `DataPagamento` (`date`), `ValorPago` (`decimal(18,2)`), `PagamentoRegistradoPorUsuarioId`
(FK restritiva para `Usuarios` em `Lancamentos`) e `PagamentoRegistradoEmUtc`, cria
`CK_Lancamentos_Pagamento` e o índice filtrado `IX_Lancamentos_DataPagamento` e recria
`TR_Lancamentos_AuditoriaExclusaoLogica` para copiar os novos campos. Nenhuma linha existente é
alterada; `Down` remove as colunas e restaura o trigger anterior. Nenhuma variável de ambiente nova. `UnifyLancamentosFlow` renomeia `Tipo` para
`Finalidade`, remove `MembroNome`/`Moeda`, cria a FK restritiva para `Usuarios`, atualiza índices e
o trigger de auditoria sem apagar o histórico de migrations.

`ConvertLancamentoEnums` converte as colunas nas tabelas `Lancamentos`, `LancamentosOperacoes`
e `lancamentos_deletados` para `int`, sem recriar tabelas nem apagar registros. Também cria
constraints para limitar os códigos aceitos. Dados legados fora das categorias/status/fluxos
conhecidos interrompem a migração transacionalmente para que sejam corrigidos antes de tentar
novamente. O rollback restaura os textos anteriores, inclusive `Despesa`.

O hash histórico da idempotência é mantido: uma operação antiga de saída continua sendo
reconhecida mesmo após a mudança de nome de `Despesa` para `Saida`. Não executar versões
antiga e nova da API simultaneamente contra o schema convertido.

## Testes

```bash
dotnet test src/Almirante.slnx --filter "Category!=RequiresDocker&Category!=RequiresSqlServer"   # sem dependências externas
ALMIRANTE_TEST_SQLSERVER="..." dotnet test src/Almirante.slnx --filter "Category=RequiresSqlServer" # SQL Server real
```

O projeto `src/Almirante.Api.Tests` tem duas suítes:

- **Sem dependências externas** (~1.380 casos, job `build-and-test`): regras e validadores puros, e a API em processo
  (`WebApplicationFactory`) com EF InMemory e ViaCEP simulado: contratos HTTP, matriz de autorização por cargo (`AuthorizationTests`),
  JWT, CSRF, rate limit e lockout, cabeçalhos de segurança, forwarded headers, auditoria HTTP (sanitização, diário em disco,
  resiliência), fotos, notificações, CLI de reset de senha, startup e serviços em segundo plano com relógio manual.
- **`Category=RequiresSqlServer`** (~450 casos, só execução local, fora da pipeline): SQL Server 2022 real, com migrations completas (inclusive
  o `Down` de todas até o banco vazio), triggers de auditoria e `SESSION_CONTEXT`, transações e rollback, `rowversion`,
  `sp_getapplock`, índices únicos filtrados, concorrência e corridas injetadas, identidades SQL de menor privilégio e a API no
  processo real (`ApiProcess*`).

A medição de cobertura (unitária separada da combinada, gate de 100% na combinada) está em
[`docs/test-coverage.md`](docs/test-coverage.md), e a matriz que liga cada endpoint e regra aos testes em
[`docs/rastreabilidade.md`](docs/rastreabilidade.md) (verificada por `RastreabilidadeTests`).

Sem `ALMIRANTE_TEST_SQLSERVER`, os testes `RequiresSqlServer` falham de propósito com `Defina ALMIRANTE_TEST_SQLSERVER`. Para rodá-los
localmente sem tocar na instância do Windows, use um SQL Server descartável em contêiner e a conexão `sa` no formato do CI:

```bash
ALMIRANTE_TEST_SQLSERVER="Server=127.0.0.1,<porta>;User ID=sa;Password=<senha>;Encrypt=True;TrustServerCertificate=True"   dotnet test src/Almirante.slnx --filter Category=RequiresSqlServer -- xUnit.MaxParallelThreads=2
```

Cada teste cria e remove bancos exclusivos e os usuários/logins de teste. A conexão de `ALMIRANTE_TEST_SQLSERVER` é do *harness* (cria e
remove o ambiente, como o bootstrap): use uma instância descartável dedicada a testes, com sysadmin (o CI usa um contêiner com `sa`
descartável). A API sob teste nunca usa essa conexão. Com pouca memória (SQL Server no WSL com ~4 GB), rode essa suíte sozinha e com
`MaxParallelThreads=2`.

Os scripts de infraestrutura têm testes próprios (`scripts/tests/*.test.sh`, job `deploy-scripts`), inclusive o nginx real com HTTP,
HTTPS, TLS e o `429` do login (`nginx.test.sh`).

### Cenários manuais do rate limit do Nginx

O rate limit em si (`limit_req` do Nginx) não é coberto pela suíte .NET, que roda sem o Nginx; `scripts/tests/nginx.test.sh`
o verifica em contêineres descartáveis (HTTP, HTTPS e `429`). Para conferir um ambiente já publicado, depois de
`docker compose up --build`, valide manualmente contra `http://localhost:8090` (ajuste para o valor de `API_HOST_PORT` se alterado):

1. **Login válido** — 1ª tentativa com credenciais corretas → `200 OK` e token JWT.
2. **Credenciais inválidas** — 1ª tentativa incorreta → `401 Unauthorized` (nunca `429`).
3. **Três tentativas** — 3 requisições de login em sequência, do mesmo IP → todas chegam à API
   (com credenciais erradas: `401`, `401`, `401`).
4. **Quarta tentativa** — uma 4ª requisição imediatamente depois → `429 Too Many Requests`; essa
   requisição não chega ao `AuthController` (pode ser confirmado pela ausência de log da API).
5. **Recuperação** — aguarde ~60s e tente novamente → volta a ser permitido.
6. **Isolamento por IP** — IPs diferentes têm buckets independentes; atingir o limite em um IP não
   afeta outro (pode ser testado com `--header 'X-Forwarded-For: ...'` mudando o IP de origem só se
   o teste for feito a partir de fora da rede confiável — dentro da rede confiável, ver cenário 7).
7. **Tentativa de spoofing** — enviar `--header 'X-Forwarded-For: 1.1.1.1'` não muda o IP usado pelo
   rate limit (que usa a conexão TCP real vista pelo Nginx) nem o IP confiável pela API.
8. **Endpoints normais** — mesmo após atingir o limite do login, `GET /health` e os demais
   endpoints continuam respondendo normalmente.

Exemplo de execução dos cenários 3 e 4:

```bash
for i in 1 2 3 4; do
  curl -s -o /dev/null -w "tentativa $i: %{http_code}\n" \
    --request POST http://localhost:8090/api/Auth/login \
    --header 'Content-Type: application/json' \
    --data '{"email":"admin@local.dev","senha":"senha-errada"}'
done
```

## Integração contínua

O workflow `.github/workflows/backend-ci.yml` roda em pushes e PRs para `main` e `develop`,
sem filtro de caminhos. Todos os jobs usam runners descartáveis hospedados pelo GitHub:

- `build-and-test`: instala .NET 10, compila a solução no Windows e executa os testes sem
  dependências externas.
- `deploy-scripts`: testa o preflight, a política dos workflows e nginx real (HTTP/HTTPS/429),
  com certificados de teste e containers descartáveis.
- `coverage`: publica a cobertura da suíte unitária (sem dependências externas), com as lacunas por arquivo no Job
  Summary e o relatório no artifact `coverage-<sha>`, e aplica o gate de não regressão. Detalhes em
  [docs/test-coverage.md](docs/test-coverage.md).

Os testes de integração (`Category=RequiresSqlServer`) **não rodam na pipeline**: continuam no repositório e são
executados só localmente, quando necessário (ver [Testes](#testes)).

Os testes .NET geram o artefato TRX `unit-<sha>`, retido por 14 dias.
Em PRs o checkout usa o SHA do HEAD em revisão: resultado de outro commit não substitui o atual.

O workflow `.github/workflows/backend-deploy.yml` cuida da publicação em si, em runners self-hosted, a cada push em `develop`: builda e sobe os containers via Docker Compose no(s) Pop!_OS registrado(s) e publica a aplicação no IIS na máquina Windows. Em ambos os casos, as migrations pendentes rodam automaticamente na inicialização da aplicação (`DbSeeder.SeedAsync`). O job Linux só reporta sucesso quando o endpoint `/health` responde; o job Windows termina depois de publicar e deixa um aviso para conferir o `/health` manualmente (as migrations podem demorar mais que qualquer espera razoável do job).

O deploy de `develop` continua construindo a imagem na própria máquina e não gera versão. Versões
numeradas são publicadas pelo `.github/workflows/release.yml`, a partir de tags SemVer em `main`, em
runners hospedados, sem os runners self-hosted de deploy (ver
[Releases e versionamento](#releases-e-versionamento)).

### Proteção de branches

`main` e `develop` têm Repository Rulesets ativos (`Protect main` e `Protect develop`, um por
branch, `enforcement: active`). As demais branches (`feature/*`, `fix/*`, `chore/*`...) não têm regras.

- Push direto não é aceito: toda alteração entra por Pull Request (merge, squash ou rebase).
- Force push e exclusão das duas branches estão bloqueados.
- Todas as conversations do PR precisam estar resolvidas antes do merge.
- Não há aprovação humana obrigatória (0 aprovações) enquanto o projeto é mantido
  individualmente; o quality gate é o CI.
- Checks obrigatórios, todos verdes, publicados pelo GitHub Actions: `build-and-test` e
  `deploy-scripts`. O `coverage` (gates de cobertura) só bloqueia o merge se for
  incluído nos rulesets, o que é configuração do repositório. Os jobs de `backend-deploy.yml` não são checks de PR.
- A branch do PR precisa estar atualizada com a branch de destino (`strict`).
- Sem bypass: nenhum usuário, admin, app ou deploy key ignora as regras. Mudanças de política
  são feitas conscientemente nas configurações do ruleset.

Como o merge de `develop` em `main` cria um merge commit que só existe em `main`, o PR
seguinte `develop → main` aparece desatualizado. O botão "Update branch" desse PR tentaria
um push direto em `develop` e é bloqueado. Nesse caso, abra antes um PR `main → develop`
(back-merge) e faça o merge dele.

## Releases e versionamento

O projeto usa [Semantic Versioning](https://semver.org/lang/pt-BR/). Uma release oficial é criada por
uma tag anotada `vMAJOR.MINOR.PATCH` (ex.: `v0.1.0`) num commit de `main`. Merge em `main`, sozinho,
não gera versão. O push da tag dispara `.github/workflows/release.yml`, que:

1. valida o formato da tag e confirma que o commit pertence a `main`;
2. constrói a imagem da API uma única vez e aplica o gate do Trivy;
3. publica essa mesma imagem no GHCR como `ghcr.io/lucasdevolps/almirante-api:vX.Y.Z` e
   `:sha-<commit>`, e confere o digest;
4. cria a GitHub Release com commit, imagens, digest, SBOM e as notas geradas pelo GitHub.

Não existe tag `latest`. Deploy e rollback de uma release com Docker Compose usam o overlay
`compose.release.yaml`, de preferência com a imagem por digest. Voltar para uma imagem anterior
**não** reverte migrations. SemVer, criação de tags, rastreabilidade, rollback, migrations e
configuração manual no GitHub estão em [docs/release-process.md](docs/release-process.md).

## Contribuição e governança

Antes de contribuir, consulte:

- [Guia de contribuição](CONTRIBUTING.md) — branches, commits, Pull Requests, testes e regras para banco e segurança;
- [Política de segurança](SECURITY.md) — como reportar vulnerabilidades de forma privada.

Pull Requests e issues têm templates próprios em `.github/`.

## Observabilidade e saúde

O projeto `Almirante.ServiceDefaults` configura:

- logs, métricas e traces com OpenTelemetry;
- instrumentação do ASP.NET Core, HttpClient e runtime;
- exportação OTLP quando `OTEL_EXPORTER_OTLP_ENDPOINT` estiver configurado;
- service discovery;
- resiliência padrão para clientes HTTP;
- `/health` para readiness;
- `/alive` para liveness.

As requisições aos health checks são excluídas dos traces. O `/health` inclui a verificação
`auditoria-http`, que fica `Degraded` (ainda 200) quando a auditoria HTTP perde garantias: diário em
disco indisponível, banco recusando a gravação ou registros descartados ([`docs/auditoria-http.md`](docs/auditoria-http.md)).

### Console do Aspire nos deploys

Os dois deploys publicam o **console do Aspire** (dashboard standalone, versão 13.5.2, a mesma do AppHost) ao lado da
API, que envia para ele logs, traces e métricas por OTLP. A telemetria fica só em memória: reiniciar o console a apaga.
A interface escuta **só no loopback** da máquina e exige um token de login; a porta OTLP não é exposta para fora.

| Deploy | Endereço | Token de login | Como roda |
|---|---|---|---|
| Linux (Docker Compose) | `http://127.0.0.1:18888` (`ASPIRE_DASHBOARD_HOST_PORT`) | `docker logs almirante-aspire-dashboard 2>&1 \| grep 'login?t='` (novo a cada início do container) | serviço `aspire-dashboard` do `compose.yaml`, imagem fixada por digest, sem capabilities |
| Windows (IIS) | `http://127.0.0.1:18888` | `C:\desbravadores\aspire-dashboard\browser-token.txt` (só administradores; fixo entre reinícios) | tarefa agendada `AspireDashboardAlmirante` como `LOCAL SERVICE`, binários do pacote NuGet `Aspire.Dashboard.Sdk.win-x64` com SHA256 conferido |

- Abra `http://127.0.0.1:18888/login?t=<token>`. De outra máquina, use túnel SSH (`ssh -L 18888:127.0.0.1:18888 <host>`);
  nunca publique a porta.
- O token nunca aparece no log do GitHub Actions.
- O console é opcional para a API: fora do ar, a exportação falha em silêncio, e uma falha ao instalá-lo ou iniciá-lo
  só gera um aviso no deploy, sem bloquear nem derrubar a API.
- No Windows, o deploy só cria `OTEL_EXPORTER_OTLP_ENDPOINT` e `OTEL_SERVICE_NAME` no app pool quando ainda não
  existem. Para desligar a exportação, remova essas variáveis do pool; um valor ajustado à mão é preservado.
- O AppHost (`dotnet run --project src/Almirante.AppHost`) continua sendo o caminho de desenvolvimento, com o próprio
  console. Nos deploys ele não é usado, porque subiria outro SQL Server.

## Swagger

O Swagger UI fica em `/swagger` quando habilitado: por padrão só em `Development`; fora dele, só com `Swagger:Enabled=true`
(`SWAGGER_ENABLED` no Compose). O overlay `compose.tls.yaml` o desliga por padrão, mesmo com a API em `Development`.

Para testar rotas autenticadas, informe em **Authorize** só o token, sem o prefixo `Bearer`. As rotas públicas de `/api/Auth` aparecem sem cadeado.

O Swagger recebe uma Content-Security-Policy própria (scripts só da própria origem); as demais rotas usam a CSP restritiva da API JSON. Como a documentação expõe o contrato completo da API, mantenha-o desligado em ambiente exposto.

## Segurança (issues #29, #31, #33, #34, #35, #36 e #127)

Resumo: RBAC por policies com `401`/`403` distintos; rate limiting e lockout do login na própria API; segredos fora do Git com validação no startup e política de senha; `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, CSP e HSTS (fora de Development, em HTTPS) em todas as respostas. **A autenticação exige TLS** (cookies `Secure`): em HTTP puro, `csrf`/`login` respondem `500`. A API também recusa iniciar em `Production` se a connection string do SQL Server tiver `TrustServerCertificate=True` ou `Encrypt=False` (#36). Detalhes, decisões, rotação de segredos expostos e pendências em [`docs/authentication-security.md`](docs/authentication-security.md).

O login agora retorna somente o envelope `token`; o perfil atual vem de `GET /api/Auth/Me`. Sessões e hashes de refresh tokens são persistidos no SQL Server, refresh é rotativo por cookie seguro e logout revoga a sessão apresentada. O fluxo de frontend, configuração Base64/kid, rotação, migração, TLS e riscos residuais estão em [`docs/authentication-security.md`](docs/authentication-security.md). Tokens emitidos antes desta mudança não têm `sid` e exigem novo login.
