# Autenticação, autorização e implantação segura

Este documento cobre as issues #29 (login/perfil/JWT), #31 e #127 (RBAC por perfil e autoatendimento), #33 (força bruta), #34 (segredos e política de senha, evoluída na #159), #35 (cabeçalhos HTTP), #36 (TLS do SQL Server em produção) e #50 (TLS no ponto de entrada do deploy, rotação de segredos expostos, Data Protection em Linux e auditoria do `PUT` de lançamentos). Sessões persistidas, refresh token rotativo e revogação foram adicionados antes (PR #46) e são preservados. O fluxo é próprio da aplicação e **não** é apresentado como OAuth 2.0/OIDC.

## Login, perfil e JWT (#29)

- `POST /api/Auth/login` responde `200` somente com `{"token":{"accessToken":"…","expiresAtUtc":"…Z"}}`. Credenciais inválidas, e-mail inexistente, conta bloqueada e cargo inativo recebem o **mesmo** `401` (`{"title":"Credenciais inválidas.","status":401}`). Para e-mail inexistente a API verifica um hash fictício, para que o custo do PBKDF2 não denuncie contas existentes.
- `GET /api/Auth/Me` devolve o perfil atual do banco (`id`, `nome`, `email`, `cargo{id,nome,role}`), identificado **apenas** pela identidade autenticada; parâmetros enviados pelo cliente são ignorados. Senha, hash e metadados de auditoria não fazem parte do DTO. Retorna `401` sem autenticação válida, com identificador inválido ou usuário inexistente.
- Login, refresh, logout e `/Me` respondem com `Cache-Control: no-store` (inclusive em erros).
- O access token usa HS256 porque emissão e validação ocorrem na mesma API. Payload: `sub`, `role`, `iss`, `aud`, `exp`, `iat`, `nbf`, `jti`, `sid` — sem nome nem e-mail e com um único identificador do usuário (`sub`). `jti`/`iat`/`nbf` são exigidos pelo perfil local e `sid` vincula o token à sessão persistida (revogação). JWS garante integridade, **não** confidencialidade.
- Validação: assinatura (chave resolvida por `kid`), emissor, audiência, expiração com tolerância de 30 s, `typ=at+jwt`, **somente** `HS256` (`ValidAlgorithms`) e tamanho máximo de 8 KB (`JsonWebTokenHandler` em `TokenHandlers`).
- Mapeamento de claims: `MapInboundClaims=false`; `RoleClaimType="role"`; `NameClaimType="sub"`. `OnTokenValidated` confere que `sub` é um GUID único e adiciona explicitamente `ClaimTypes.NameIdentifier = sub`, consumida por `ClaimsPrincipalExtensions.TentarObterUsuarioId`/`UsuarioId` (Me, autoatendimento, lançamentos, auditoria). Não há fallback silencioso para `sub`.
- A cada request, `OnTokenValidated` também exige sessão não revogada e que a `role` do token ainda seja a role do cargo ativo do usuário. Consultar `/Me` não altera a role de um token já emitido; a mudança de cargo invalida o token na requisição seguinte (refresh ou novo login emitem o token com o cargo novo).
- Logs: nenhum código registra senha, token ou `Authorization`; o IdentityModel oculta PII por padrão e a instrumentação OpenTelemetry do ASP.NET Core não captura headers. Um teste captura logs em nível `Trace` durante login/`/Me` e verifica a ausência desses valores.

## Perfis e matriz de acesso (#31, #127)

Desde a issue #182 ([ADR-0017](architecture/adr/0017-gerenciar-cargos-e-permissoes-pelo-banco-com-rbac-dinamico.md)) a fonte de verdade é
o banco: cada action exige uma permissão do catálogo (`[RequerPermissao(...)]`), e o cargo do usuário recebe ou não essa permissão em
`CargoPermissoes`. A tabela abaixo é a **matriz inicial** semeada pela migration `AddRbacDinamico` e pelo `DbSeeder`
([`MatrizInicialAutorizacao`](../src/Almirante.Api/Security/MatrizInicialAutorizacao.cs)), equivalente às policies estáticas anteriores.
Ela pode ser alterada pela API (ver [RBAC dinâmico](#rbac-dinâmico-182)). Toda decisão é do backend: o token só carrega `sub`, `role` e
`sid`, e a cada requisição `OnTokenValidated` confere no banco a sessão, o usuário ativo, o cargo ativo e que a `role` do token ainda é a
do cargo atual. Tesoureiro (`TES`) e Tesoureiro de Unidade (`TESU`) são cargos diferentes: `TESU` não tem acesso financeiro.

| Permissões | Cargos (matriz inicial) | O que libera |
| --- | --- | --- |
| `usuarios.consultar`, `usuarios.criar/editar/excluir`, `usuarios.foto.alterar`, `cargos.consultar` | ADM, DIR, DIRA, SEC | `/api/Usuarios` (listar, cadastrar, editar, excluir), fotos de outros usuários e `GET /api/Cargos`; escrita só sobre os cargos das regras por alvo |
| `financeiro.lancamentos.consultar/criar/editar/excluir`, `financeiro.pagamentos.registrar`, `financeiro.tesouraria.consultar`, `dashboard.financeiro.consultar` | ADM, DIR, DIRA, TES | `/api/Lancamentos` (inclusive pagamentos), `GET /api/Tesouraria/Resumo` e o bloco `financeiro` do dashboard |
| `eventos.consultar/criar/editar/excluir` | ADM, DIR, DIRA, SEC, TES | `/api/Eventos` (as cobranças do evento são geradas na mesma operação) |
| `membros.consultar` | ADM, DIR, DIRA, SEC, TES | `GET /api/Membros` (id, nome e cargo dos ativos, para seletores) |
| `dashboard.consultar` | ADM, DIR, DIRA, SEC, TES | `GET /api/Dashboard` |
| `formacao.gestao.consultar`, `formacao.gerenciar`, `formacao.revisoes.administrar` | ADM, DIR, DIRA, SEC | consulta da formação de outros membros e relatórios; escrita de especialidades e do acompanhamento; revisões de requisitos e rascunhos — [`docs/formacao.md`](formacao.md) |
| `almoxarifado.gerenciar` | ADM, DIR, DIRA, SEC, ALM + responsável designado | escrita do almoxarifado: bens, empréstimos, manutenção, baixa, inventários e lista de desejos. A designação vigente (`almoxarifado_responsaveis`) é conferida no banco a cada requisição — [`docs/almoxarifado.md`](almoxarifado.md) |
| `almoxarifado.consultar` | os 16 cargos semeados exceto DS + responsável designado | consultas, históricos, relatórios e CSV do almoxarifado (`GET /api/Almoxarifado…`) |
| `almoxarifado.responsaveis.designar` | ADM, DIR, DIRA, SEC | designar e revogar o responsável pelo almoxarifado (`POST /api/Almoxarifado/Responsaveis…`) |
| `secretaria.consultar` | ADM, DIR, DIRA, SEC | só a tela da Secretaria no frontend (via `GET /api/Me/Permissoes`); sozinha não dá acesso ao conteúdo dos documentos |
| `secretaria.documentos.consultar/criar/editar/excluir` | ADM, DIR, DIRA, SEC | `/api/Secretaria/Documentos` (listar, consultar o Markdown, criar, editar e excluir logicamente) — [`docs/secretaria.md`](secretaria.md) |
| `usuarios.senha.alterar-terceiros`, `usuarios.senha.recuperacao-atender` | ADM, DIR, SEC | troca de senha de outro usuário e recuperação assistida; o par responsável/alvo é decidido pelas regras por alvo ([`senhas.md`](senhas.md#matriz-de-autorização)) |
| `autorizacao.consultar`, `autorizacao.cargos.gerenciar`, `autorizacao.concessoes.gerenciar`, `autorizacao.regras-alvo.gerenciar` | ADM (reservadas ao perfil de sistema protegido) | `GET /api/Permissoes` e `/api/Cargos` (exceto o `GET` da lista): criar, editar, desativar e reativar cargos, concessões e regras por alvo |
| autoatendimento (policy `Autoatendimento`, sem permissão) | qualquer cargo ativo | `/api/Me` (dados, foto, eventos, formação e `GET /api/Me/Permissoes`), `GET /api/Cep/{cep}`, `GET /api/Classes…`, `GET /api/Especialidades…` e `GET /api/RevisoesRequisitos/{id}` (sem rascunhos) |
| `[Authorize]` | qualquer cargo ativo | `GET /api/Auth/Me`, `POST /api/Auth/alterar-senha`, `/api/Notificacoes` e o hub `/hubs/notificacoes` (sempre só do próprio usuário) |

Matriz por endpoint (✓ permitido; — `403`). Sem autenticação válida, com token inválido ou expirado, sessão revogada, usuário inativo ou cargo inativo, **todos** respondem `401`.

| Endpoint | ADM | DIR / DIRA | SEC | TES | DS e demais cargos |
| --- | :-: | :-: | :-: | :-: | :-: |
| `GET /api/Usuarios` | ✓ | ✓ | ✓ | — | — |
| `POST /api/Usuarios`, `PUT/DELETE /api/Usuarios/{id}` | ✓ | ✓ (exceto alvo ADM) | ✓ (só cargos sem gestão) | — | — |
| `GET/PUT/DELETE /api/Usuarios/{id}/foto` | ✓ | ✓ (exceto alvo ADM) | ✓ (só cargos sem gestão) | — | — |
| `GET /api/Cargos` | ✓ | ✓ | ✓ | — | — |
| `GET /api/Membros` | ✓ | ✓ | ✓ | ✓ | — |
| `GET/POST/PUT/DELETE /api/Lancamentos…`, `POST/PUT …/Pagamento` | ✓ | ✓ | — | ✓ | — |
| `GET/POST/PUT/DELETE /api/Eventos…` | ✓ | ✓ | ✓ | ✓ | — |
| `GET /api/Dashboard` | ✓ completo | ✓ completo | ✓ sem `financeiro` (`null`) | ✓ completo | — |
| `GET /api/Tesouraria/Resumo` | ✓ | ✓ | — | ✓ | — |
| `GET/PUT /api/Me`, `GET/PUT/DELETE /api/Me/foto` | ✓ | ✓ | ✓ | ✓ | ✓ |
| `GET /api/Me/Eventos`, `GET /api/Me/Eventos/{id}` | ✓ | ✓ | ✓ | ✓ | ✓ (só eventos de que participa) |
| `GET /api/Cep/{cep}` | ✓ | ✓ | ✓ | ✓ | ✓ |
| `GET /api/Classes…`, `GET /api/Especialidades…`, `GET /api/RevisoesRequisitos/{id}` | ✓ | ✓ | ✓ | ✓ | ✓ (sem rascunhos) |
| `POST/PUT/DELETE /api/Especialidades…`, `POST /api/RevisoesRequisitos…` | ✓ | ✓ | ✓ | — | — |
| `/api/Formacao/Classes…`, `/api/Formacao/Especialidades…`, `/api/Formacao/Membros/{id}`, `/api/Formacao/Relatorios…` | ✓ | ✓ | ✓ | — | — |
| `GET /api/Almoxarifado/…` (consultas, relatórios, CSV, enums, responsáveis) | ✓ | ✓ | ✓ | ✓ | ✓ (exceto DS: `403`) |
| escrita em `/api/Almoxarifado/Bens…`, `Emprestimos…`, `Manutencoes…`, `Inventarios…`, `Desejos…` | ✓ | ✓ | ✓ | — | ALM ✓; demais — (o responsável designado também escreve) |
| `POST /api/Almoxarifado/Responsaveis…` | ✓ | ✓ | ✓ | — | — |
| `GET /api/Me/Formacao…` | ✓ | ✓ | ✓ | ✓ | ✓ (só a própria formação) |
| `GET /api/Auth/Me`, `/api/Notificacoes…`, hub | ✓ | ✓ | ✓ | ✓ | ✓ (só as próprias) |
| `POST /api/Auth/alterar-senha` (própria, com a senha atual) | ✓ | ✓ | ✓ | ✓ | ✓ |
| `POST /api/Usuarios/{id}/alterar-senha`, `GET …/recuperacao-senha/pendentes`, `POST …/{id}/recuperacao-senha/autorizacao` | ✓ (alvo SEC, TES, DS) | DIR ✓ (alvo SEC, TES, DS); DIRA — | ✓ (alvo DS) | — | — |
| `GET /api/Permissoes`, `POST/PUT /api/Cargos…`, `GET/PUT /api/Cargos/{id}/Permissoes`, `GET/PUT /api/Cargos/{id}/RegrasAlvo` | ✓ | — | — | — | — |
| `GET /api/Me/Permissoes` | ✓ | ✓ | ✓ | ✓ | ✓ (só as próprias) |

`POST /api/Auth/recuperacao-senha/solicitar` e `…/confirmar` são anônimos por desenho (como login, refresh, logout e csrf), com CSRF,
resposta genérica e limite por IP ([`senhas.md`](senhas.md)).

- `401` vem do challenge do JwtBearer (`WWW-Authenticate: Bearer`); `403` é Problem Details `{"title":"ACESSO NEGADO!"}`. O frontend deve tratar `403` como "sem permissão" **sem** encerrar a sessão.
- A matriz é verificada endpoint por endpoint e perfil por perfil em `AuthorizationTests` (que também falha se uma action nova ficar fora da tabela) e permissão por permissão em `PermissoesUnitTests` (catálogo, matriz inicial e uma permissão por action); o fluxo administrativo em `RbacDinamicoTests` e `AutorizacaoSqlServerTests`.

### Exceção ao acesso completo da diretoria e regras por alvo

DIR e DIRA têm acesso completo aos módulos de negócio, com uma exceção técnica preservada: **somente ADM cria, altera, exclui ou troca a foto de um usuário ADM** (ou promove alguém a ADM). ADM é o administrador técnico da plataforma, não um cargo do clube; a exceção impede que a diretoria do clube tome ou desative a conta de quem administra o sistema.

Com cadastros e financeiro separados, o Secretário poderia conceder a si mesmo (ou a outra conta) um cargo com acesso financeiro ou de diretoria. Por isso, além da permissão, as operações sobre outro usuário (`usuarios.criar`, `usuarios.editar`, `usuarios.excluir`, `usuarios.foto.alterar` e as de senha) exigem uma **regra por alvo** (`CargoRegrasAlvo`) do cargo de quem pede para o cargo do usuário. A matriz inicial reproduz a hierarquia anterior: só a diretoria (ADM, DIR, DIRA) atribui ou gerencia os **cargos de gestão** (DIR, DIRA, SEC, TES); o Secretário gerencia os demais cargos semeados (Desbravador, Conselheiro, cargos de unidade etc.). A regra vale para o cargo atual e para o novo cargo do `PUT`, no `DELETE` e nas fotos de terceiros (`403` com o motivo em `detail`), e é relida dentro da transação. Um cargo criado depois **não** entra na categoria "demais": só é gerenciado por quem receber uma regra explícita. A própria foto (`/api/Me/foto`) não depende do cargo. O último usuário ativo do perfil de sistema protegido não pode ser excluído nem reclassificado (`409`).

### RBAC dinâmico (#182)

- **Catálogo** (`GET /api/Permissoes`): chaves técnicas mantidas por migration ([`CatalogoPermissoes`](../src/Almirante.Api/Security/CatalogoPermissoes.cs)), com módulo, descrição, leitura/escrita, reserva e uso de regra por alvo. Cadastrar uma chave no banco não cria comportamento.
- **Cargos** (`POST /api/Cargos`, `PUT /api/Cargos/{id}`, `POST …/Desativar`, `POST …/Reativar`): o cargo nasce ativo e **sem permissões**; a `role` é normalizada, única e imutável; desativar exige que nenhum usuário ativo tenha o cargo (`409` com `usuariosAtivos`) e nunca vale para o perfil de sistema protegido.
- **Concessões** (`GET/PUT /api/Cargos/{id}/Permissoes`) e **regras por alvo** (`GET/PUT /api/Cargos/{id}/RegrasAlvo`): o `PUT` substitui o conjunto inteiro numa transação; os ausentes são revogados logicamente, com histórico.
- **Toda escrita** exige `versao` (a do último `GET`; `409` com `versaoAtual` se mudou, sem sobrescrever), `motivo` e `senhaAtualSolicitante` (a senha de quem está logado, nunca registrada), além de `X-CSRF-TOKEN`. As rotas são `[ConteudoSensivel]` (`no-store`, auditoria HTTP sem corpo). Cada alteração grava `Autorizacao_historico` (antes/depois em JSON, executor, motivo, IP, trace e revisão), que só aceita inserção.
- **Sem escalada**: as permissões `autorizacao.*` são reservadas ao perfil de sistema protegido, que não pode perdê-las (`409`) nem ser desativado. Nenhum cargo concede o que não tem (`403`). Regra por alvo só para permissão que o executor tem e, sobre o perfil protegido, só a que ele próprio tem. Gerir usuários não dá acesso à matriz.
- **Efeito imediato**: as permissões são lidas do banco a cada requisição (memorizadas só durante ela), então uma revogação vale na próxima requisição do usuário afetado, **com o mesmo token**, sem novo login. Permissão, concessão, regra ou cargo inativos nunca concedem; chave desconhecida nunca vira "somente autenticado".
- **Concorrência**: toda alteração administrativa incrementa a revisão global (`AutorizacaoEstado`) com trava exclusiva antes de escrever; senhas, cadastro, exclusão e foto de terceiros leem essa revisão com trava compartilhada antes de travar usuários e cargos e relêem a regra na transação.
- **`GET /api/Me/Permissoes`**: cargo, permissões efetivas (cargo + designação do almoxarifado, com `permissoesPorDesignacao`) e `versaoAutorizacao`, só do próprio usuário. O frontend usa para menus, rotas e botões e recarrega quando a versão muda ou ao receber `403` inesperado; o backend continua decidindo.
- **Migração**: os 17 cargos conhecidos recebem a matriz acima pela migration (Ids preservados); cargos customizados preexistentes não recebem nada por aproximação, nem a consulta ao almoxarifado (antes valia para qualquer cargo fora de DS). Reiniciar a API não restaura concessões revogadas. Para voltar o binário anterior depois de alterar perfis, congele a administração e reconcilie a matriz: as listas estáticas antigas voltariam a decidir.

### Eventos: cadastro e cobrança na mesma operação

Criar, editar ou excluir um evento gera, sincroniza ou desativa os lançamentos pendentes dos participantes **na mesma transação** (idempotência por `Idempotency-Key`, `rowversion`, lock do passeio e auditoria por trigger). Separar o cadastro das cobranças quebraria essas garantias, então os dois perfis operacionais recebem as mesmas permissões `eventos.*`:

- o Secretário gerencia eventos, mas não registra nem corrige pagamentos, não lista lançamentos e não vê o financeiro consolidado (`403` em `/api/Lancamentos`, `financeiro: null` no dashboard). As regras do evento continuam valendo para ele: com um lançamento já pago, mudar custos ou participantes devolve `409`;
- o Tesoureiro executa as mesmas operações de evento necessárias ao financeiro e registra os pagamentos em `/api/Lancamentos`, mas não ganha acesso a cadastros nem a cargos;
- `EventoDto` (com `membros` e `lancamentos` por id e status) é a visão de gestão; o participante vê outra representação em `/api/Me/Eventos`.

### Autoatendimento (`/api/Me`)

A identidade vem **só** do token validado: não há id de usuário na rota nem no corpo.

- `GET /api/Me` devolve os dados do próprio usuário (os mesmos campos pessoais de `GET /api/Usuarios`, cargo resumido e `fotoUrl` em `/api/Me/foto`), com `Cache-Control: no-store`.
- `PUT /api/Me` aceita **somente** `cpf`, `dataNascimento`, `telefone`, `rg`, `ehCin`, `dataExpiracao`, `tipoSanguineo`, `doencasAlergias`, `endereco` e `responsavelNome`/`responsavelEmail`/`responsavelCpf`/`responsavelTelefone`, com as mesmas validações e a mesma semântica de omissão do `PUT /api/Usuarios/{id}` (CPF válido, único e não removível, RG exigido sem CIN, idade e responsável para menores, CEP consultado no ViaCEP, textos na página 1252). O DTO é fechado (`JsonUnmappedMemberHandling.Disallow`): `nome`, `email`, `cargoId`, `senha`, `ativo`, `id`, `role` ou qualquer outra propriedade devolve `400` (`"Campo não aceito nesta operação."` na chave `$.campo`) e nada é gravado; `usuarioId` e `ipResponsavel` nunca são lidos do corpo. Nome e e-mail de login continuam com a secretaria; a senha não muda por esse fluxo. Nome, e-mail e cargo são relidos da linha travada na mesma transação, então uma troca de cargo concorrente nunca é desfeita.
- A alteração passa pelo mesmo serviço do cadastro administrativo e grava o estado anterior em `_usuarios_hist` pelo trigger, com o próprio usuário como responsável e o IP da conexão.
- `GET/PUT/DELETE /api/Me/foto` reutilizam o mesmo processamento, limites, armazenamento, auditoria e cabeçalhos de `/api/Usuarios/{id}/foto`; o `PUT` responde com os dados de `GET /api/Me`.
- `GET /api/Me/Eventos` lista os eventos ativos em que o usuário é participante ativo (passados e futuros, sem recorte de data); `GET /api/Me/Eventos/{id}` aceita o `eventoId` das notificações. A resposta traz data, local, composição do valor por membro e a própria cobrança (`valor`, `vencimento`, `status`), nunca os outros participantes, o total, os lançamentos dos demais, a versão ou o agrupamento. Evento inexistente, excluído, alheio ou do qual o usuário foi removido devolve o **mesmo** `404`.

### Sessão, mudança de cargo e conexões persistentes

- Uma mudança de cargo (pela API ou no banco) invalida na requisição seguinte o token emitido com o cargo antigo (`401`); o refresh ou um novo login emite um token com o cargo novo, e só as permissões novas valem.
- O hub de notificações registra a `role` da conexão; `MonitorSessoesNotificacoes` revalida periodicamente sessão, usuário, cargo e `role` e encerra a conexão que não bate mais. Reconectar com o token antigo é recusado.
- Desativar o usuário (`DELETE /api/Usuarios/{id}`) incrementa `SecurityVersion` e derruba todas as sessões; cargo inativo também bloqueia login, refresh e tokens já emitidos.

### Pendências da issue #127 fora deste escopo

- ~~Módulo de patrimônios~~: entregue na issue #126 ([`almoxarifado.md`](almoxarifado.md)), com o cargo `ALM` e o responsável designado.
- Relatórios da secretaria além dos de formação (classes e especialidades foram entregues na issue #125, ver [`formacao.md`](formacao.md)).
- Consulta dos próprios débitos pelo desbravador além da cobrança mostrada em `/api/Me/Eventos` (o `lancamentoId` das notificações de débito continua sem rota de autoatendimento).

### Auditoria das operações financeiras

- Auditoria: `LancamentoOperacao.CriadoPorUsuarioId`, `lancamentos_deletados.UsuarioResponsavelId`/`IpResponsavel` e, desde a #50, `Lancamento.AtualizadoPorUsuarioId` (migration `AddAtualizadoPorUsuarioIdToLancamentos`) vêm **sempre** da identidade autenticada (`User.TentarObterUsuarioId`, nunca do body) e do IP pós-proxy confiável quando aplicável. `AtualizadoPorUsuarioId` é nullable (`Guid?`, FK `Restrict` para `Usuarios`) para não quebrar lançamentos atualizados antes desta coluna existir; não é exposto em `LancamentoDto` (não é necessário ao frontend). Registra somente o **último** responsável pelo `PUT` — não é um histórico completo de alterações (se isso vier a ser necessário, é escopo de uma issue separada, com uma tabela de auditoria própria).

## Fotos de usuários (#116)

Decisão e alternativas: [ADR-0011](architecture/adr/0011-armazenar-fotos-em-disco-fora-do-site-e-servir-pela-api.md).

- **Sem URL pública.** A pasta `Media:Storage:Path` fica fora do site e nenhum servidor web a publica; o arquivo só sai por `GET /api/Usuarios/{id}/foto` ou, para o próprio usuário, `GET /api/Me/foto` (Bearer), com `Cache-Control: private, no-cache`, `ETag` e `Cross-Origin-Resource-Policy: same-origin`.
- **Entrada.** O multipart é lido em streaming (sem `IFormFile` e sem arquivo temporário), com uma única parte `arquivo` de até `Media:Images:MaxUploadSizeMb` (10 MB; o nginx corta em 11 MB só nessa rota). Requisição com `Content-Encoding` é recusada (`415`): não há descompressão no transporte (zip bomb).
- **Conteúdo.** Só JPEG, PNG e WebP, com a assinatura real igual à extensão e ao `Content-Type`. O cabeçalho é lido antes de decodificar e imagens acima de `MaxMegapixels` são recusadas (`422`) sem alocar os pixels (decompression bomb). A imagem é decodificada já reduzida, orientada pelo EXIF e regravada em WebP de no máximo 1024×1024, sem EXIF/GPS, perfil ICC ou XMP; a saída é conferida de novo. O original nunca é gravado.
- **Abuso.** `UploadsPerUserPerWindow` envios por usuário autenticado a cada `UploadWindowMinutes`, no máximo `MaxConcurrentProcessing` imagens processadas ao mesmo tempo (`429` com `Retry-After`) e prazo de `ProcessingTimeoutMs` por imagem.
- **Disco.** Nome aleatório de 128 bits na pasta do próprio usuário (a CHECK `CK_Usuarios_FotoCaminho` confere o formato), gravação atômica, links simbólicos e junções recusados e, no Linux, permissões `0600`/`0700`. Na troca, o arquivo anterior só é apagado depois do commit; sobras ficam para a faxina diária (`FotosCleanupService`).
- **Auditoria.** Troca e remoção da foto passam pelo trigger de histórico de `Usuarios` (responsável, IP e caminho anterior).

## Proteção contra força bruta (#33)

Duas camadas na própria API, independentes do nginx:

1. **Rate limiting por IP** (`Microsoft.AspNetCore.RateLimiting`, policy `login` em `POST /api/Auth/login`): janela fixa de `LoginProtection:RateLimit:WindowSeconds` (60 s) com `PermitLimit` (5) tentativas, sem fila. Excedido: `429` Problem Details com `Retry-After` (segundos até a janela reabrir). Conta todas as tentativas, com ou sem sucesso, e roda antes da autenticação e do antiforgery.
   - Partição = `Connection.RemoteIpAddress` **depois** de `UseForwardedHeaders`: `X-Forwarded-For`/`X-Forwarded-Proto` só são aceitos se a conexão vier de `ReverseProxy:TrustedNetworkCidr`, com `ForwardLimit=1` (vale só o valor mais à direita, anexado pelo proxy). Sem proxy configurado, os headers são ignorados.
   - Alcance: contador em memória **por instância**. Com N réplicas o limite efetivo por IP chega a N×. Os deploys atuais têm uma única instância (Compose e IIS); para escalar horizontalmente use armazenamento compartilhado (ex.: Redis) ou limite no balanceador.
2. **Lockout temporário por conta** (colunas `FalhasLoginConsecutivas`, `UltimaFalhaLoginUtc`, `LoginBloqueadoAteUtc` em `Usuarios`, migration `AddLoginLockout`): após `MaxFailedAttempts` (10) falhas de senha dentro de `FailureWindowMinutes` (15), a conta fica bloqueada por `LockoutMinutes` (15), inclusive para a senha correta.
   - Adotado porque o limite por IP não impede tentativas distribuídas entre muitos IPs; como fica no SQL Server, vale para todas as instâncias.
   - Concorrência: o incremento é um único `UPDATE` atômico (`ExecuteUpdate`) que só atua em contas não bloqueadas; testado com 20 tentativas paralelas em SQL Server real (nenhum incremento perdido, contador para exatamente no limite).
   - Recuperação: expira sozinho; tentativas durante o bloqueio não o prolongam; falhas fora da janela reiniciam a contagem; sucesso zera o contador.
   - Enumeração: resposta idêntica ao `401` genérico, sem `Retry-After`; e-mails inexistentes não geram estado.
   - Risco residual aceito: quem conhece um e-mail pode bloqueá-lo por 15 min a cada 10 tentativas (negação de serviço direcionada). Mitigue ajustando os limites ou reforçando o rate limit na borda.
3. **nginx** (Compose e Windows): `limit_req` de 3 tentativas/min por IP da conexão TCP em `location ~* ^/api/auth/login/?$` (cobre variações de caixa), refresh 30/min. Continua sendo a primeira barreira; a da API vale mesmo se o nginx for contornado ou mal configurado.

## Segredos e política de senha (#34)

- Nenhum segredo utilizável é versionado: `appsettings*.json` e `.env.example` só têm placeholders `DEFINA_…`; o AppHost não tem mais senha padrão do SQL Server.
- Startup falha com mensagem clara (sem expor o valor) se `Jwt:Keys` estiver vazio, `Jwt:ActiveKeyId` não existir, a chave for placeholder, Base64 inválido, tiver menos de **32 bytes decodificados** (HS256, RFC 7518 §3.2) ou for trivial (bytes iguais). Comprimento não prova aleatoriedade: gere cada chave com CSPRNG e uma por ambiente. A chave nunca é gerada na inicialização.
- Política de senha compartilhada (`Security/PasswordPolicy.cs`, issue #159), aplicada ao **definir** senha — bootstrap do admin, cadastro de usuário, CLI de emergência, troca própria, troca administrativa e conclusão da recuperação: 15 a 128 caracteres contados em pontos de código Unicode, espaços e frases aceitos, sem exigência de composição; ao menos uma letra; não pode ser formada por 1–2 caracteres repetidos, sequência simples, trecho repetido, placeholder, raiz trivial (ex.: `senha`, `admin`, `almirante`, mesmo com dígitos/símbolos), senha comum ou vazada da lista local `SenhasComuns` ou conter a parte local do e-mail. A senha é usada como digitada (sem trim nem normalização). Detalhes em [`senhas.md`](senhas.md#política-compartilhada-de-senha).
- Hash: PBKDF2-HMAC-SHA512 do `PasswordHasher` com 210.000 iterações (`PasswordPolicy.IteracoesHash`, OWASP); hashes antigos de 100.000 continuam válidos e são regravados no próximo login. O hash não trunca a senha; o teto de 128 é validado explicitamente.
- O login **não** aplica a política: credenciais existentes continuam válidas pelo hash.
- Troca e recuperação de senha (própria, administrativa pela matriz explícita e assistida sem login), auditoria `Usuarios_alteracoes_senha`, revogação das sessões e notificação ao titular: [`senhas.md`](senhas.md).
- `SeedAdmin:Senha` só é exigida e validada quando o admin ainda não existe; o seed é idempotente e nunca sobrescreve a senha de um admin existente.

### Configuração local

```bash
openssl rand -base64 32   # gera a chave
dotnet user-secrets set "Jwt:ActiveKeyId" "dev" --project src/Almirante.Api
dotnet user-secrets set "Jwt:Keys:dev" "<saída do openssl>" --project src/Almirante.Api
dotnet user-secrets set "SeedAdmin:Senha" "<senha forte>" --project src/Almirante.Api
dotnet user-secrets set "Parameters:sql-password" "<senha do SQL>" --project src/Almirante.AppHost
```

No Docker Compose use o `.env` (fora do Git); em publicação, variáveis de ambiente/cofre do ambiente (`Jwt__Keys__v1`, `SeedAdmin__Senha`, …) ou o `appsettings.Production.json` local ao servidor, que o deploy não sobrescreve.

### Rotação de valores expostos (pendência operacional)

Remover um valor do arquivo atual **não** o remove do histórico do Git. Estiveram versionados (`.env.example` e AppHost): uma chave JWT de desenvolvimento, a senha do admin de desenvolvimento e a senha do SA de desenvolvimento — os valores em si não são reproduzidos aqui (nem os antigos, nem os novos gerados numa rotação real). **Qualquer segredo real que já esteve no histórico do Git é tratado como comprometido, sem exceção** — não existe uma categoria intermediária de "só exposto, não comprometido" para decidir depois: se o valor já saiu da máquina de quem o gerou (por ter sido commitado), rotacione-o.

1. **JWT** — `Jwt:Keys` já é um dicionário por `kid` (`JwtOptions.Keys`/`JwtOptionsValidator`) e `compose.yaml` já mapeia `Jwt__Keys__v1`/`Jwt__Keys__v2` como opcionais (issue #50): mudar só o `.env` deste ambiente é suficiente em qualquer uma das situações abaixo, sem editar `compose.yaml`.
   - **Rotação planejada de uma chave que não está comprometida** (ex.: rotina periódica): gere a chave nova com `openssl rand -base64 32` (nunca cole a saída em issue/commit/PR/log ou em qualquer teste compartilhado). Defina `JWT_KEY_V2` no `.env` (fora do Git) mantendo `JWT_KEY_V1`, depois troque `JWT_ACTIVE_KEY_ID=v2`. Tokens de acesso já emitidos com `v1` continuam validando normalmente (o `kid` no token seleciona a chave) até expirarem — espere o **maior valor entre** `Jwt:AccessTokenMinutes`/`JWT_ACCESS_TOKEN_MINUTES` configurado neste ambiente (não assuma 10 min: confira o valor real) **mais** a tolerância de relógio de 30 s (`ClockSkew`, `Program.cs`). Só depois desse prazo, apague `JWT_KEY_V1` do `.env` (deixe vazia ou remova a linha).
   - **Chave comprometida** (exposta no histórico do Git, vazamento, ou qualquer suspeita concreta): não existe janela de transição — troque `JWT_ACTIVE_KEY_ID` para a nova chave e apague a chave comprometida do `.env` imediatamente. Isso por si só **não** desconecta sessões já autenticadas: `AuthService.RefreshAsync` valida o refresh token opaco (hash no banco) e nunca revalida a chave/`kid` do access token antigo, então uma sessão com refresh token válido continua emitindo novos access tokens normalmente mesmo depois da chave de assinatura antiga sumir. Para realmente exigir novo login de todo mundo, revogue as sessões ativas (ver item 2 abaixo, mesmo mecanismo) — a rotação da chave sozinha só bloqueia quem ainda tiver, na mão, um access token específico assinado com a chave removida (janela de no máximo `AccessTokenMinutes` + 30 s).
2. **Senha do admin** — use `dotnet run --project src/Almirante.Api -- reset-admin-password <email>` (novo nesta entrega, `Cli/AdminPasswordResetCli.cs`): pede a senha nova por prompt interativo sem eco (nunca por argumento, histórico de shell ou log), valida pela mesma `PasswordPolicy` e gera o hash com o mesmo `IPasswordHasher<Usuario>` usados pelo seed, e **revoga na mesma operação** todas as `AuthSessions` ativas dessa conta — sem isso, como o item 1 mostra, a troca de senha sozinha não derruba sessões já autenticadas. O seed (`DbSeeder.SeedAsync`) continua nunca sobrescrevendo a senha de um admin já existente — alterar `SEED_ADMIN_SENHA` no `.env` depois do primeiro startup não tem efeito algum sobre a senha real; esta ferramenta é o jeito de trocar a senha de um admin já existente.
3. **SQL Server (`sa`)** — a API não usa nem conhece o `sa` (ver "Identidades SQL da API"); só o serviço `sqlserver` e o `sql-bootstrap`. Trocar `SQL_SA_PASSWORD` no `.env` **não** altera a senha já persistida no volume `almirante-sqlserver-data` de um SQL Server existente — é preciso trocar a senha no próprio SQL Server (ex.: `ALTER LOGIN sa WITH PASSWORD = '<nova>'` numa sessão conectada com a senha atual) e só depois atualizar o `.env`. Nunca recrie o volume/banco só para "resolver" a senha sem backup validado.

Esta entrega corrige e completa o suporte de código a essas rotações (inclusive a configuração para retirar `JWT_KEY_V1` por completo, e a ferramenta de senha do admin); ela **não** executa nem comprova rotação em nenhum ambiente real — isso continua sendo uma ação operacional de quem administra esse ambiente.

A troca de senha autoatendida (`POST /api/Auth/alterar-senha`, exigindo a senha atual e revogando todas as sessões) foi entregue na issue #159 ([`senhas.md`](senhas.md)); a CLI continua sendo o caminho de emergência quando ninguém consegue entrar.

## Cabeçalhos de segurança HTTP (#35)

`SecurityHeadersMiddleware` (logo após `UseForwardedHeaders`, antes de Swagger, tratamento de erros, rate limiting, autenticação e autorização) grava via `Response.OnStarting`, portanto também em `401`, `403`, `404`, `429`, `400` de validação e `500`:

- `X-Content-Type-Options: nosniff`, `X-Frame-Options: DENY`, `Referrer-Policy: strict-origin-when-cross-origin`.
- CSP da API JSON: `default-src 'none'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'`.
- CSP de `/swagger`: `default-src 'none'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; connect-src 'self'; font-src 'self'; frame-ancestors 'none'; base-uri 'none'; form-action 'none'`. `unsafe-inline` só em estilos, porque o swagger-ui injeta estilo em runtime (verificado no navegador: sem violações com esta política).
- HSTS `max-age=31536000` (seção `Hsts`), somente fora de Development, somente em requisições HTTPS (considerando `X-Forwarded-Proto` apenas de proxy confiável) e nunca para `localhost`/`127.0.0.1`/`[::1]`. `includeSubDomains` e `preload` ficam desligados até confirmar que todos os subdomínios servem HTTPS. Emitido pelo middleware (e não por `UseHsts`) para sobreviver às respostas de erro.
- O nginx não adiciona esses cabeçalhos às respostas da API (evita duplicidade); só às respostas que ele mesmo gera (`429` do login e do refresh; na borda HTTPS também HSTS).

## TLS do SQL Server em produção (#36)

- Development: `Encrypt=True;TrustServerCertificate=True` é permitido — o SQL Server do container (`compose.yaml`) e o do `AlmiranteDbContextFactory` (design-time, `dotnet ef`) usam certificado autoassinado e não há PKI própria do projeto. Controlado por `SQL_TRUST_SERVER_CERTIFICATE` no `.env` (padrão `True` no `.env.example`, documentado como exclusivo de dev).
- Production: a connection string deve usar `Encrypt=True;TrustServerCertificate=False`, com o SQL Server apresentando um certificado confiável (dentro da validade, chave privada protegida no servidor, SAN compatível com o host da connection string, fora do Git). A aplicação não valida esse certificado por conta própria — quem faz isso é o driver (`Microsoft.Data.SqlClient`) ao abrir a conexão.
- `SqlServerConnectionSecurityValidator` (`Infrastructure/SqlServerConnectionSecurityValidator.cs`), registrado via `IValidateOptions<ConnectionStringsOptions>` com `ValidateOnStart()`, falha o startup em `Production` (`IHostEnvironment.IsProduction()`) se `ConnectionStrings:almirante` tiver `TrustServerCertificate=True` ou `Encrypt=False` — mesmo padrão de "falha clara, sem vazar segredo" usado por `JwtOptionsValidator`: a mensagem cita só os nomes das opções, nunca a connection string. Fora de Production, ou sem essa connection string configurada, a validação não faz nada.
- `compose.yaml` não fixa mais `TrustServerCertificate=True`: o valor vem de `SQL_TRUST_SERVER_CERTIFICATE` (padrão `False`, seguro). Um deploy de produção que reutilize esse Compose com `ASPNETCORE_ENVIRONMENT=Production` e essa variável setada como `True` por engano faz a API recusar iniciar, em vez de subir com TLS mal configurado.
- `AlmiranteDbContextFactory` continua restrito a design-time (`dotnet ef`): a senha nele é só um placeholder, não uma credencial real, e `ALMIRANTE_DESIGN_TIME_CONNECTION` permite apontar para outra instância local sem editar o arquivo. Esse caminho não passa pelo validador acima (não usa `ConnectionStrings:almirante`/DI) nem precisa passar — não é usado para servir tráfego.
- Fora de escopo: PKI própria do projeto, desabilitar TLS em dev, versionar certificados/chaves privadas, trocar de SGBD.

## TLS no ponto de entrada do deploy (#50)

O nginx é o único ponto de entrada HTTP/HTTPS externo (ver "Arquitetura com Nginx" no README); a API nunca é exposta diretamente. Dois overlays opt-in do `compose.yaml` cobrem TLS em pontas diferentes — **nunca aplique os dois ao mesmo tempo**:

| | `compose.https.yaml` | `compose.tls.yaml` |
| --- | --- | --- |
| Uso | desenvolvimento local | ambiente publicado (domínio/IP real) |
| Certificado | autoassinado, gerado localmente (`docs/local-login.md`) | real, emitido por uma CA (ex.: Let's Encrypt) ou fornecido pela infra do domínio |
| Onde fica o certificado | `nginx/certs/` (fora do Git, `.gitignore`) | caminho arbitrário no host, fora do repositório, apontado por `TLS_CERT_PATH`/`TLS_KEY_PATH` |
| Porta 80 | continua servindo a API em HTTP (não redireciona) — permite testar sem TLS | só redireciona (`308`) para HTTPS — nunca serve conteúdo |
| Config do nginx | `nginx/nginx.conf` + `nginx/https.conf` (mesmo `server`, dois `listen`) | `nginx/nginx.tls.conf` (dois `server` — um só de redirect, outro TLS) |

### Ativando `compose.tls.yaml`

1. Obtenha um certificado real (fullchain + chave privada) para o domínio/IP público desse ambiente. Como emiti-lo é responsabilidade de quem administra o domínio/infraestrutura (ex.: Certbot/Let's Encrypt apontando para esse host) — está fora do que este repositório pode fazer sozinho.
2. Copie os dois arquivos para um caminho no host **fora do repositório**, com permissão restrita à chave privada (`chmod 600` no Linux).
3. No `.env` fixo dessa máquina (nunca no Git — é o mesmo `.env` que o workflow `backend-deploy.yml` copia a cada deploy), defina:
   - `DEPLOY_MODE=tls` (novo; sem isso o workflow de deploy continua publicando em HTTP simples, mesmo que as variáveis abaixo estejam preenchidas — a seleção do modo deixou de ser implícita)
   - `NGINX_CONF_FILE=nginx.tls.conf`
   - `TLS_CERT_PATH=/caminho/para/fullchain.pem`
   - `TLS_KEY_PATH=/caminho/para/privkey.pem`
   - `API_HOST_PORT=80` (senão a porta do redirect continua sendo a mesma de hoje, ex. `8090` — funciona, mas exige abrir/encaminhar essa porta em vez da 80 padrão)
   - HTTPS pública é sempre 443 (`compose.tls.yaml` não aceita mais porta alternativa — evita um redirecionamento para a porta errada). Se 443 já estiver em uso neste host, este overlay não é utilizável sem uma solução de infraestrutura separada.
4. `docker compose -f compose.yaml -f compose.tls.yaml up -d --build` (o workflow de deploy faz isso automaticamente quando `DEPLOY_MODE=tls`, incluindo `docker compose config --quiet` antes de subir).
5. Valide: `curl -I http://<host>/` deve responder `308` com `Location: https://<host>/`; `curl -fsS https://<host>/health` (sem `-k`/`--insecure`) deve responder `200` validando a cadeia do certificado de verdade — um `308`, um socket aberto ou só a API interna respondendo **não** comprovam a borda HTTPS.

Preservado sem alterações: a API continua só com `expose: "8080"` (nunca publicada diretamente no host), o healthcheck interno API↔nginx continua em HTTP dentro da rede Docker (TLS protege a borda externa, não o tráfego interno do Compose), `ReverseProxy__TrustedNetworkCidr`/`API_TRUSTED_PROXY_CIDR` continuam restritos à subnet do Compose, e o nginx continua enviando `X-Forwarded-Proto: https` somente quando a conexão externa realmente foi HTTPS — o que faz `Request.IsHttps`, os cookies `Secure`, o antiforgery e o HSTS (`SecurityHeadersMiddleware`) funcionarem corretamente atrás do proxy sem exigir HTTPS também entre nginx e API.

O healthcheck do container nginx (`compose.tls.yaml`) usa `http://127.0.0.1/internal-health`, uma rota interna (`nginx/nginx.tls.conf`, restrita a `127.0.0.1`, nunca alcançável de fora) que não depende do redirecionamento — evita o problema de um `wget --spider http://127.0.0.1/health` seguir o `308` e falhar por identidade de certificado (emitido para o domínio público, não para `127.0.0.1`).

### Renovação/recarga do certificado

- **Linux (Compose)**: substitua os arquivos apontados por `TLS_CERT_PATH`/`TLS_KEY_PATH` no host e rode `docker compose -f compose.yaml -f compose.tls.yaml exec nginx nginx -s reload` (não precisa recriar o container). Se o certificado vier do Certbot, configure um `--deploy-hook` que rode esse comando após cada renovação automática.
- **Windows/IIS**: este caminho é loopback-only (`nginx/nginx.windows.conf`, `127.0.0.1:8090`) e não tem TLS por padrão — ver "Windows/IIS" abaixo. Se um dia ganhar um certificado próprio fora do repositório, a recarga é `C:\nginx\nginx.exe -s reload` depois de trocar os arquivos de certificado.
- **Validação após renovar**: `curl -vI https://<host>/health` (confira a data de validade do certificado na saída) ou `openssl s_client -connect <host>:443 -servername <host> </dev/null | openssl x509 -noout -dates`.

### Windows/IIS

O deploy Windows/IIS é loopback-only por design (`nginx/nginx.windows.conf` só escuta `127.0.0.1:8090`) e nunca foi exposto à internet — o ponto de entrada público de verdade é sempre o Linux via Compose. Por isso ele não tem (e não precisa ter) um listener TLS/443 próprio hoje. O workflow (`deploy-windows`) agora verifica, antes de sobrescrever `C:\nginx\conf\almirante.conf`, se a config atual já tem um listener `443`/`ssl` que não veio do repositório — se tiver, o passo aborta em vez de apagar essa configuração, para o caso desse host algum dia ganhar TLS configurado manualmente fora do repositório. Se isso vier a ser necessário: instale o certificado fora do Git, adicione um `server { listen 443 ssl; ... }` equivalente ao de `nginx/nginx.tls.conf` num arquivo próprio para o Windows, e mantenha o guard do workflow ciente dele — não abra esse listener automaticamente a partir do workflow.

**Pendência operacional:** este repositório passa a ter suporte completo a TLS real no ponto de entrada Linux/Compose, mas nenhum certificado real foi emitido nem instalado em nenhum ambiente por esta entrega — isso depende de um domínio/IP público e de quem administra essa infraestrutura.

## Correções da validação da PR #59

Cada item abaixo tem teste automatizado (`SecurityRegressionTests`, `DbPrivilegeTests`, `scripts/tests/`). Regra central: **`Development` não desliga autenticação, autorização, auditoria nem proteção do banco** — as diferenças entre ambientes ficam em certificados, endereços e diagnóstico.

- **CLI e política TLS.** `Program.cs` executa o `IStartupValidator` (JWT + TLS do SQL Server) **antes** de qualquer acesso ao banco, também para `reset-admin-password`. Um Development *publicado* (IIS/Pop!_OS) liga a mesma exigência (`Encrypt=True`, `TrustServerCertificate=False` nas duas connection strings) com `Security__RequireTrustedSqlServerCertificate=true` (no Compose TLS: `SQL_REQUIRE_TRUSTED_CERTIFICATE=true` no `.env`). **Ordem:** instale/valide o certificado do SQL Server nos clientes (Windows e Linux, com SAN igual ao nome usado na connection string) e só depois ative a flag — ativada antes, a API recusa iniciar.
- **Corrida login × reset.** `Usuario.SecurityVersion` é token de concorrência. O reset grava hash novo, `SecurityVersion+1` e revogação das sessões na mesma transação; o login sempre emite `UPDATE` de `Usuarios` filtrado por essa versão, então um login (ou rehash) lido antes do reset falha ao persistir (não é repetido automaticamente) e nenhuma sessão/hash antigo sobrevive. Access tokens antigos caem pela verificação de `SecurityVersion` já existente.
- **Menor privilégio (SQL).** O login da aplicação recebe uma role própria (`almirante_app_role`) com `GRANT` explícito por tabela (SELECT/INSERT/UPDATE; DELETE só em `AuthSessions`; só SELECT em `__EFMigrationsHistory` e `lancamentos_deletados`) — nada no schema inteiro, nenhum papel fixo. Um login já provisionado (ex.: `db_owner`) é normalizado no startup (sai das outras roles, perde permissões diretas). Depois da rotação a API confere as permissões **efetivas** com a própria credencial (`DbPrivilegeAuditor`) e recusa iniciar se sobrar papel de servidor/banco, DDL, DELETE arbitrário, escrita direta na auditoria ou propriedade de objetos — a mensagem lista o achado, sem segredos. A identidade de runtime e a administrativa agora são usuários contidos criados pelo bootstrap (seção "Identidades SQL da API"); a normalização de papéis herdados é do bootstrap, e a API recusa iniciar se sobrar desvio. Para a identidade Windows do IIS (sem `DbCredentials:AppUser`), `Security:DbPrivilegeCheck` = `Warn` (padrão, só registra), `Enforce` ou `Off` — `sa` é recusado em qualquer modo.
- **Auditoria de exclusões.** A aplicação não tem INSERT/UPDATE/DELETE em `lancamentos_deletados` (`DENY` na role); o trigger continua gravando por cadeia de propriedade (testado: exclusão legítima grava responsável/IP/motivo; escrita direta falha com 229).
- **Consultas de TI (`adm-ti`).** `docs/sql/criar-usuario-adm-ti.sql` cria leitura só nas views do schema `ti` (sem `SenhaHash`/tokens). Regulariza roles, permissões diretas de servidor, `IMPERSONATE` no banco, grants por coluna e herança da própria role de leitura. Propriedade de objetos, mapeamentos em outros bancos, classes não suportadas e `GRANT OPTION` exigem revisão manual: o script aborta e desfaz a transação, sem `CASCADE` sobre terceiros. As verificações finais bloqueiam privilégios residuais em vez de apenas imprimi-los. Senha por variável de ambiente (`ADM_TI_PASSWORD`). Manutenção de emergência fica em identidade administrativa separada.
- **Host Header, HSTS e 429.** No `nginx.tls.conf` só o host de `TLS_PUBLIC_HOST` é aceito (`421` para os demais, nunca refletido); o redirect HTTP→HTTPS usa sempre o destino canônico preservando caminho/query e a API recebe o Host canônico (a API também recebe `AllowedHosts=<host>;localhost;127.0.0.1` no overlay TLS). O arquivo de host (`nginx/generated/tls-host.conf`) é gerado por `scripts/deploy-config.sh gerar-host-tls` a partir de `TLS_PUBLIC_HOST` (o workflow faz isso). Os `429` de login **e** refresh (nginx Linux/TLS/Windows) usam o mesmo `problem+json` com `Retry-After`, CSP, `nosniff`, `X-Frame-Options` e `no-store`; na borda HTTPS também `Strict-Transport-Security`. HSTS em Development publicado: `Hsts__EnabledInDevelopment=true` (o overlay TLS já define; `localhost` continua excluído). No IIS, o deploy grava `AllowedHosts` (loopback + nome da máquina) em `appsettings.Production.json` quando ausente/`*`; acesso por outro nome/IP passa a receber `400` até o operador incluí-lo nesse arquivo.
- **`.env` e workflows.** `source .env` foi removido: `scripts/deploy-config.sh` lê o `.env` como dado, com a regra de dotenv do Compose (sem aspas até ` #`; aspas simples literais; `$` fora de aspas simples é **recusado** em vez de interpretado de forma diferente), valida modo/host/portas/arquivos de certificado antes de qualquer alteração de serviço e nunca imprime valores. No Windows, os passos que podem falhar por configuração do host (existência de `appsettings.Production.json`, porta do site, TLS manual do nginx) rodam **antes** de o site ficar offline. Teste: `bash scripts/tests/deploy-config.test.sh` (e `scripts/tests/nginx.test.sh`, com Docker, valida a matriz HTTP/HTTPS e 429 contra nginx real).
- **`Despesa` → `Saida`.** O enum tipado mudou o nome retornado pela API. A entrada aceita `Despesa` (e `Saida`/`Saída`/`0`/`1`). Enquanto existir cliente que **lê** `Despesa` na resposta, defina `Compatibility__LegacyTipoFluxoDespesa=true` (a resposta volta a usar `Despesa`); desligue quando todos os clientes usarem `Saida`. Confirme o frontend efetivamente publicado antes de desligar.
- **Segredos históricos.** Rotação de JWT/SA/senha do admin/senhas SQL continua sendo ação operacional (seção "Rotação de valores expostos"); inclua também `adm-ti` (redefinida pelo script) e trate qualquer senha SQL já usada como comprometida. A senha do SQL é trocada **no servidor**, não só no `.env`.

## Correções da segunda rodada de revisão da PR #59

### CI não executa código de PR na máquina de deploy

Todos os jobs de `backend-ci.yml` usam runners hospedados pelo GitHub: `build-and-test` no Windows;
`sqlserver-integration` e `deploy-scripts` no Ubuntu. Nenhum deles executa código de PR na máquina de
deploy, usa seus segredos ou monta seus volumes. O checkout não persiste credenciais, o token tem
somente `contents: read` e as actions são pinadas por SHA.

`scripts/tests/workflows.test.sh` falha se um job com gatilho `pull_request` usar `runs-on: self-hosted`,
se faltar `permissions:` no topo ou se uma action não estiver pinada por SHA. A exceção antiga de
`build-and-test` foi removida: compilar e testar também executa código vindo da PR.

O CI roda em `main` **e** `develop` sem filtro de caminhos. SQL Server real cobre concorrência de
login/reset, migrations, menor privilégio e o próprio script de TI (`AdmTiPrivilegeTests`). Os TRX
ficam vinculados ao SHA do HEAD da PR; checks de commits anteriores não comprovam a versão atual.
O job de scripts também executa nginx HTTP/HTTPS/429 com certificados descartáveis. Isso valida a
configuração, não a instalação dos certificados reais. Configure os três checks como obrigatórios
nos rulesets antes de merge; a existência do workflow não configura essa proteção automaticamente.

### Identidades SQL da API: nenhuma delas é `sa`

A API **nunca** executa SQL como `sa`, e isso é imposto por código, não por documentação:

| Identidade | Onde existe | O que pode |
| --- | --- | --- |
| `sa` | só o serviço `sqlserver` (`MSSQL_SA_PASSWORD`) e o serviço `sql-bootstrap` (`SQLCMDPASSWORD`) do Compose | administrar a instância e provisionar as duas identidades abaixo. **Não existe para a API.** |
| Administrativa (`SQL_ADMIN_USER`, padrão `almirante_admin_bd`) | usuário **contido** do banco da aplicação (sem login de servidor) | `CREATE TABLE/VIEW/PROCEDURE/FUNCTION`, `CONTROL` no schema `dbo` e `ALTER ANY USER` — só para migrations, concessões à role de runtime e rotação da senha de runtime. Sem papel/permissão de servidor, sem `db_owner`, sem `CONTROL` no banco, sem acesso a outro banco. |
| Runtime (`SQL_APP_USER`, padrão `almirante_user_bd`) | usuário **contido** do banco, membro só de `almirante_app_role` | `SELECT`/`INSERT`/`UPDATE` nas tabelas de negócio; `DELETE` só em `AuthSessions` (limpeza de sessões); só `SELECT` em `__EFMigrationsHistory` e nas tabelas de auditoria `lancamentos_deletados`, `historico_eventos`, `_usuarios_hist`, `formacao_historico` e `almoxarifado_historico` (com `DENY` de escrita: só os triggers gravam a auditoria). Sem DDL, `db_owner`, impersonação, `ALTER ANY LOGIN` ou propriedade de objetos. |

Por que **usuários contidos**: um usuário contido é um principal do banco, não do servidor — não pode ser `sysadmin`, ter `CONTROL SERVER`, `ALTER ANY LOGIN`, `CREATE ANY DATABASE` nem `IMPERSONATE ANY LOGIN`, e a rotação da senha vira um `ALTER USER … WITH PASSWORD` restrito ao banco. Com um *login* isso exigiria `ALTER ANY LOGIN`, que permitiria também redefinir a senha de logins de outras aplicações da mesma instância (e assumir a identidade delas). O custo é que a connection string das duas identidades precisa de `Database=<banco>`.

**Quem cria as identidades: o bootstrap, fora da API.** O serviço `sql-bootstrap` do Compose (`scripts/sql-bootstrap.sh` + `docs/sql/criar-usuario-admin-app.sql`) roda uma vez a cada `docker compose up`, antes da API, e é idempotente: liga `contained database authentication` se preciso, cria/atualiza o banco (`CONTAINMENT = PARTIAL`, `TRUSTWORTHY OFF`), cria as identidades, normaliza papéis e permissões herdados e **falha o serviço** (e, portanto, o `up`) se a conferência final não bater. O `sa` chega a ele por variável de ambiente lida pelo `sqlcmd` (`SQLCMDPASSWORD`) e a senha administrativa por `APP_ADMIN_PASSWORD`: nada de senha em linha de comando, em log ou na saída (`scripts/tests/sql-bootstrap.test.sh`). Manualmente, o mesmo script roda com `sqlcmd` (ver o cabeçalho do `.sql`).

**Fail closed (sem modo `Warn`/`Off`):**

- `SqlIdentityPolicy` (validação de startup, antes de qualquer acesso ao banco, também para a CLI `reset-admin-password`): recusa `SQL_SA_PASSWORD`/`MSSQL_SA_PASSWORD` no ambiente da API; `sa` (qualquer caixa, entre colchetes ou com espaços) em **qualquer** connection string ou como `DbCredentials:AppUser`; identidade administrativa ausente (não há fallback), sem credencial, igual à de runtime ou apontando para outro banco; a configuração antiga `Security:AdminPrivilegeCheck` com `Warn`/`Off`.
- `DbPrivilegeAuditor.FindAdminExcessPrivilegesAsync` confere os privilégios **efetivos** da identidade administrativa no SQL Server (não o nome): ser `sa` (nome, SID `0x01`), qualquer papel de servidor perigoso, qualquer permissão de servidor perigosa (`CONTROL SERVER`, `ALTER ANY LOGIN`, `ALTER ANY DATABASE`, `ALTER ANY SERVER ROLE`, `IMPERSONATE ANY LOGIN`…), `IMPERSONATE` em outro principal, papéis fixos do banco (`db_owner`, `db_ddladmin`, `db_securityadmin`, `db_datareader/writer`…), `CONTROL`/`ALTER`/`BACKUP` no escopo do banco, ser dono do banco, banco `TRUSTWORTHY` ou com cadeia de propriedade entre bancos, e qualquer permissão administrativa em **outro** banco. Qualquer achado recusa iniciar **antes** de alterar algo (nenhuma migration, nenhuma credencial publicada).
- A identidade de runtime é auditada de novo com a senha recém-rotacionada (`FindExcessPrivilegesAsync`, incluindo `sa`); desvio (papel a mais, `DELETE` fora de `AuthSessions`, escrita na auditoria, `IMPERSONATE`, propriedade de objetos) recusa iniciar. A API não normaliza papéis (a administrativa não tem `ALTER ANY ROLE`): reaplicar o bootstrap corrige.
- Sem `DbCredentials:AppUser` (ex.: IIS com autenticação do Windows), `sa` continua recusado em qualquer configuração; `Security:DbPrivilegeCheck` só controla o resto.
- Compose: `SQL_ADMIN_USER`/`SQL_ADMIN_PASSWORD` são obrigatórios (`${VAR:?}`, sem padrão), o serviço `api` não recebe o segredo do `sa` (`scripts/tests/compose-sql-identities.test.sh` e `SqlIdentityRepositoryPolicyTests` travam a regressão), o `deploy-config.sh` confere as duas variáveis antes de qualquer alteração de serviço, e o healthcheck do SQL Server não autentica como `sa` (readiness pela resposta "Login failed" a um login inexistente — custo: uma tentativa inválida de `almirante_healthcheck` por intervalo no log do SQL Server).

**Rotação da senha de runtime.** Automática: a API gera 48 caracteres com `RandomNumberGenerator` (~285 bits), troca a senha com `ALTER USER … WITH PASSWORD`, a mantém só em memória e a injeta a cada conexão (`AppDbCredentialInterceptor`). Ocorre em todo startup e a cada `SQL_APP_PASSWORD_ROTATION_HOURS`. Durante a troca, aberturas novas de conexão esperam (`AppDbCredentialProvider.BeginSwitch`) e o pool da credencial anterior é esvaziado, então nenhuma conexão nova nem reaproveitada parte da senha antiga; a senha nunca vai a log, exceção nem argumento de processo (erros do SQL Server são reduzidos a número/estado). Premissa: **uma instância da API por banco** — cada startup rotaciona a senha e invalida a das demais.

**Rotação da credencial administrativa** (sem alterar código; recomendada periodicamente e imediatamente após suspeita de vazamento): (1) gere uma senha nova (`openssl rand -base64 36 | tr -dc 'A-Za-z0-9' | head -c 40`); (2) atualize `SQL_ADMIN_PASSWORD` no `.env`/cofre do ambiente (fora do Git); (3) `docker compose up -d` — o `sql-bootstrap` redefine a senha (`ALTER USER`; nada mais muda) e a API é recriada com a nova; a antiga deixa de valer assim que o bootstrap termina. Se a suspeita for de vazamento, faça também a rotação da senha de runtime (basta reiniciar a API) e revise o log do SQL Server. Para trocar o `SQL_ADMIN_USER`, aplique o bootstrap com o nome novo e remova o usuário antigo (`DROP USER`) no banco.

**Migração de um ambiente anterior** (logins `almirante_admin_bd`/`almirante_user_bd`, `sa` na connection string administrativa): defina `SQL_ADMIN_USER`/`SQL_ADMIN_PASSWORD` no `.env`, rode `docker compose up -d` — o bootstrap converte os logins em usuários contidos (apaga o login de servidor de mesmo nome, recria a identidade e normaliza papéis), muda o banco para `CONTAINMENT = PARTIAL` (janela curta em `SINGLE_USER`: a API antiga perde a conexão) e a API nova sobe. `SQL_SA_PASSWORD` continua necessário só para o SQL Server e o bootstrap. Trocar `SQL_SA_PASSWORD` no `.env` **não** altera a senha já persistida no volume de um SQL Server existente (ver "Rotação de valores expostos").

O banco é criado pelo bootstrap (a identidade administrativa não tem `CREATE DATABASE`, de propósito); se ele não rodou, a API falha com uma mensagem que aponta o bootstrap — nunca cai para `sa`.

**Critério para publicação:** `docker compose up` concluindo com `sql-bootstrap` em `Exited (0)`, API saudável e os testes `Category=RequiresSqlServer` verdes (`SqlIdentityModelTests`, `ApiProcessTests`, `DbPrivilegeTests`). Para uma identidade direta sem `DbCredentials:AppUser` (IIS), exigir também `Security:DbPrivilegeCheck=Enforce`. Rotacionar de fato as senhas e registrar isso no ambiente real continua sendo ação operacional; os testes do CI são descartáveis e não comprovam que ela ocorreu.

### `IMPERSONATE` (permissão de classe 4)

`GRANT IMPERSONATE ON USER::dbo` não aparece em nenhuma checagem de papel, objeto ou esquema: é permissão sobre **outro principal**. Com ela, um `EXECUTE AS USER = 'dbo'` dá privilégio equivalente ao do dono do banco sem pertencer a papel algum. O provisionamento (`DbCredentialManager.BuildProvisionSql`) filtrava `p.class IN (0,1,3)`, então um `GRANT` desses sobrevivia a todo startup e a auditoria reportava tudo certo.

Agora a classe 4 entra tanto no `REVOKE` do provisionamento (`DbCredentialManager.BuildProvisionSql`) quanto na normalização do
bootstrap (`docs/sql/criar-usuario-admin-app.sql`), e `DbPrivilegeAuditor` confere `IMPERSONATE` sobre qualquer principal do banco e `EXECUTE` por objeto (procedures/funções). Teste: `DbPrivilegeTests.ImpersonateEmDbo_EDetectadoPelaAuditoria_ERevogadoPeloBootstrap`.

### Conferências dos scripts SQL que não conferiam

Sob `EXECUTE AS USER` (impersonação de escopo de **banco**), `IS_SRVROLEMEMBER` devolve `NULL`, e o `ISNULL(...,0)` das versões anteriores fazia os scripts reportarem `sysadmin = 0` mesmo para um login que de fato **era** `sysadmin`. As conferências foram divididas: escopo de servidor consultando `sys.server_role_members`/`sys.server_permissions` diretamente, escopo de banco com `EXECUTE AS USER` (onde a impersonação é adequada).

As views de `docs/sql/criar-usuario-adm-ti.sql` também deixaram de usar `SELECT *`: uma view criada assim fixa as colunas do momento da criação, mas reexecutar o script depois de uma migration que adicione coluna sensível a recriaria já incluindo essa coluna, ampliando o acesso do `adm-ti` em silêncio.

### Política TLS declarada, não herdada

`nginx/nginx.tls.conf` declara `ssl_protocols TLSv1.2 TLSv1.3`, a suite "intermediate" do Mozilla, `ssl_session_tickets off` e `server_tokens off`. A imagem atual já desabilita TLS 1.0/1.1 por padrão (mudou no nginx 1.23.4), mas nada no repositório comprovava a política efetiva, e um downgrade da tag da imagem a reintroduziria em silêncio. `scripts/tests/nginx.test.sh` verifica que um handshake TLS 1.0/1.1 falha e que 1.2/1.3 são aceitos.

### Defaults que fechavam em vez de abrir

- `compose.tls.yaml`: `Security__RequireTrustedSqlServerCertificate` passou a `true` por padrão. Este overlay existe para ambiente publicado de verdade; um default permissivo fazia um "Development publicado" aceitar `TrustServerCertificate=True` em silêncio. **Ordem importa**: instale o certificado do SQL Server nos clientes antes do primeiro deploy com o overlay, ou a API recusa iniciar (comportamento desejado). Para adiar conscientemente, `SQL_REQUIRE_TRUSTED_CERTIFICATE=false`.
- `compose.yaml`: a porta do SQL Server é publicada em `127.0.0.1` (`SQL_BIND_ADDRESS`). O Docker escreve direto na chain `DOCKER` do iptables e costuma contornar o `ufw`, então o mapeamento anterior expunha o banco na internet do host publicado, furando a premissa de que o nginx é o único ponto de entrada.
- Swagger/OpenAPI: servidos só quando `Swagger:Enabled` é verdadeiro, com default `IsDevelopment()`. `compose.tls.yaml` fixa `false` — o ambiente publicado pode rodar como Development e não deve expor o mapa completo da API.
- `ReverseProxy:TrustedNetworkCidr`: o startup recusa uma rede larga demais (menos específica que `/16` em IPv4 ou `/64` em IPv6). Com `0.0.0.0/0` a API passaria a aceitar `X-Forwarded-For`/`-Proto` de qualquer cliente — dá para forjar o IP, quebrando a partição do rate limit, e marcar a requisição como HTTPS. Antes isso passava em silêncio.
- `AllowedHosts`: continua `*` por padrão no `compose.yaml` base, porque o mesmo arquivo serve desenvolvimento local (localhost, 127.0.0.1, IP da LAN) e fixar a lista atrapalharia. Em ambiente publicado em modo `http`, defina `API_ALLOWED_HOSTS` — `scripts/deploy-config.sh` avisa no log do deploy enquanto estiver ausente.

### Container e supply chain

- `api`: `cap_drop: [ALL]` (a API roda como não-root e escuta em porta não privilegiada, não precisa de capability alguma) e `no-new-privileges`. `nginx` e `sqlserver` recebem só `no-new-privileges`: o modelo master/worker do nginx precisa de `CHOWN`/`SETUID`/`SETGID`.
- Actions pinadas por SHA e `permissions: contents: read` explícito nos dois workflows.
- O zip do nginx para Windows tem o SHA256 verificado antes de ser extraído e instalado. **Risco residual não corrigido**: a tarefa agendada ainda roda o nginx como `SYSTEM`; trocar o principal exige criar a conta e ajustar a ACL de `C:\nginx` naquele host, e o passo só cria a tarefa quando ela ainda não existe — está documentado no próprio workflow como ação do operador.

## Contrato da SPA e CSRF

1. Faça `GET /api/Auth/csrf` com `credentials: "include"`; mantenha `csrfToken` somente em memória.
2. Envie `X-CSRF-TOKEN` e `credentials: "include"` no login. Guarde o access token somente em memória e chame `/api/Auth/Me` com Bearer. Nunca reconstrua o perfil decodificando JWT.
3. Após reload, obtenha novo CSRF, chame `POST /api/Auth/refresh`, então `/Me`. Coordene uma única renovação em andamento (inclusive entre abas) sem Web Storage.
4. **Depois do login**, se o cliente anexa `Authorization: Bearer` em toda requisição, peça um novo `GET /api/Auth/csrf` antes de chamar `refresh`/`logout` com esse header presente: o antiforgery vincula o token ao usuário autenticado no momento da emissão.
5. Trate `401` limpando a autenticação e pedindo novo login; trate `403` como "sem permissão" **sem** encerrar a sessão; trate `429` respeitando `Retry-After`. Não crie loops de refresh nem repita automaticamente escrita que talvez já tenha sido executada.

**Pendência do frontend:** o frontend Angular fica em outro repositório (`rocha06101/projeto-almirante-local`), fora desta branch. No estado inspecionado (somente leitura) ele guarda o token em `localStorage`, não obtém CSRF (o login atual exige), não usa refresh por cookie, não preenche o estado a partir de `/Me` e faz logout em qualquer erro de `/Me` (inclusive `403`). A integração **não** está concluída.

## Implantação

1. Faça backup e aplique as migrations (executadas no startup). Esta entrega adiciona `AddAtualizadoPorUsuarioIdToLancamentos` (coluna nullable + índice + FK `Restrict` para `Usuarios`; não altera nem apaga linhas existentes — lançamentos atualizados antes dela simplesmente mantêm `AtualizadoPorUsuarioId = NULL`). Entregas anteriores corrigiram `20260917120000_UnifyLancamentosFlow`, que não tinha `[DbContext]` e era ignorada pelo EF — bancos que já rodaram a versão anterior receberam a renomeação `Tipo → Finalidade` e a remoção de `MembroNome`/`Moeda`, além de `AddLoginLockout`.
2. Configure chaves e senhas conforme acima.
3. **TLS é obrigatório para autenticar.** Os cookies antiforgery/refresh são `Secure`; em requisição HTTP a API responde `500` em `csrf`/`login`/`refresh`/`logout` (o Compose base escuta HTTP e envia `X-Forwarded-Proto: http`). Para desenvolvimento, use [`compose.https.yaml` e o guia de login local](local-login.md). Num ambiente publicado (domínio/IP real), use `compose.tls.yaml` com um certificado real — ver ["TLS no ponto de entrada do deploy" acima](#tls-no-ponto-de-entrada-do-deploy-50). Em qualquer caso, o proxy só deve repassar `X-Forwarded-Proto`/`X-Forwarded-For` a partir da rede confiável (`API_TRUSTED_PROXY_CIDR`).
4. Data Protection: o Compose persiste as chaves em `almirante-dataprotection`. A imagem agora cria o diretório com dono `app`; um volume **já criado como root** (comum em máquinas Linux/Pop!_OS que rodaram uma versão anterior da imagem — issue #50) e não vazio precisa de `chown` único — descubra a imagem em uso com `docker compose images api` e rode `docker run --rm --user root -v almirante-dataprotection:/d --entrypoint chown <imagem-da-api> -R app:app /d` (comando verificado em volume de teste). Isso corrige a posse **uma única vez**, sem apagar as chaves existentes; não é necessário repetir a cada deploy nem recriar o volume. No IIS as chaves ficam no perfil do app pool; com várias réplicas, compartilhe-as.
5. Garanta configuração e SQL Server compartilhados entre réplicas — exceto a senha de runtime do SQL: com `DbCredentials:AppUser` ela é gerada em memória e cada startup a troca, então rode **uma única instância da API por banco** (uma segunda instância invalidaria a senha da primeira). Antes do primeiro deploy desta versão, defina `SQL_ADMIN_USER`/`SQL_ADMIN_PASSWORD` no `.env` do ambiente (ver "Identidades SQL da API"). Publique backend e frontend coordenadamente: tokens antigos sem `sid` são rejeitados.

## Operação e riscos residuais

Há uma leitura SQL indexada por request autenticado; não há cache que atrase revogação. Access tokens permanecem reutilizáveis enquanto válidos e a sessão ativa; `jti` não impede replay. Os limites por IP (API e nginx) são locais a cada processo. A limpeza remove em lotes famílias cujo prazo absoluto terminou (com margem de uma hora).
