# Secretaria: acervo de documentos

O acervo guarda atas, autorizações, fichas e outros documentos da Secretaria (issue #228). Cada documento tem título, tipo e conteúdo em
Markdown. O tipo é texto livre, digitado por quem cria. Não existe uma lista fechada de tipos. O Markdown salvo é a fonte que o frontend
usa para reabrir, editar e, nas próximas issues, exportar o documento (#231).

## Endpoints

| Método e rota | Permissão | Resposta |
| --- | --- | --- |
| `GET /api/Secretaria/Documentos` | `secretaria.documentos.consultar` | 200 com a página de metadados |
| `GET /api/Secretaria/Documentos/{id}` | `secretaria.documentos.consultar` | 200 com o Markdown; 404 se não existe ou foi excluído |
| `POST /api/Secretaria/Documentos` | `secretaria.documentos.criar` | 201 criado; 200 na repetição; 409 se a chave já criou outro documento |
| `PUT /api/Secretaria/Documentos/{id}` | `secretaria.documentos.editar` | 200; 404; 409 com versão desatualizada |
| `DELETE /api/Secretaria/Documentos/{id}` | `secretaria.documentos.excluir` | 204; 404; 409 com versão desatualizada |

Sem autenticação a resposta é 401, e sem a permissão é 403. Os contratos completos, com corpos e erros, estão no Swagger.

### Listagem

A listagem devolve `items` (id, titulo, tipo, autor, criadoEmUtc, atualizadoEmUtc e versao), `total`, `page`, `pageSize` e `totalPages`.
Ela não traz o conteúdo, que só vem no detalhe. A ordem é da atualização mais recente para a mais antiga, com desempate estável pelo id.
Filtros: `busca` (parte do título, até 100 caracteres) e `tipo` (igualdade sem diferenciar maiúsculas). `page` começa em 1 e `pageSize`
vai de 1 a 100 (padrão 20). Documentos excluídos não aparecem.

### Criação idempotente

O `POST` exige o header `Idempotency-Key` com um UUID. O corpo tem `titulo` (1–200), `tipo` (1–100) e `conteudo` (até 500.000
caracteres; `""` cria um documento em branco). O autor é sempre o usuário autenticado.

- Repetir a mesma requisição com a mesma chave, por exemplo depois de perder a resposta, devolve 200 com o documento original e não
  cria outro. Para comparar, espaços nas bordas do título e do tipo e o tipo de quebra de linha do conteúdo não contam.
- A mesma chave com outro título, tipo ou conteúdo recebe 409.
- Se o documento criado com a chave já foi excluído, a repetição recebe 409 e o documento não volta.
- Requisições simultâneas com a mesma chave geram um documento só. O índice único `UX_secretaria_documentos_idempotencia`, por usuário e
  chave, é a última barreira.

Os textos aceitam letras do alfabeto latino com ou sem acento, tabulação e quebras de linha. Como o banco usa `varchar` (code page 1252),
emojis e caracteres de controle são recusados com 400.

### Edição e exclusão

`PUT` substitui título, tipo e conteúdo e exige a `versao` devolvida pela consulta. O id, o autor e a data de criação não mudam. Se o
documento mudou depois da consulta, a resposta é 409 (rowversion, como em eventos e no almoxarifado: [ADR-0006](architecture/adr/0006-controlar-concorrencia-com-rowversion.md)).

`DELETE` recebe `justificativa` (1–255) e `versao` no corpo. A exclusão é lógica: o registro e o histórico continuam no banco, mas a
listagem e o detalhe deixam de oferecer o documento.

### Exportação (issue #231)

`GET /api/Secretaria/Documentos/{id}/exportar?formato=pdf|md|docx|xlsx` (`secretaria.documentos.consultar`) baixa a última versão salva,
com o MIME do formato e `Content-Disposition: attachment` no nome do título salvo, sem os caracteres que os sistemas de arquivos recusam.

| Estrutura do Markdown salvo | Formatos (`formatosExportacao`) |
| --- | --- |
| Textual: há parágrafos, listas, citações ou código, mesmo com tabelas no meio (uma ata com uma tabela) | `pdf`, `md`, `docx` |
| Tabular: só tabelas, com títulos de seção opcionais (lista de presença, planilha de custos) | `pdf`, `md`, `xlsx` |

- A estrutura é calculada com o Markdig e gravada em `EstruturaConteudo` a cada criação e edição. Nos documentos gravados antes da
  #231, ela é calculada na leitura.
- `formatosExportacao` vem na listagem e no detalhe, para o editor e a grade oferecerem as mesmas opções.
- **MD:** o Markdown salvo, em UTF-8.
- **DOCX:** títulos, parágrafos (com negrito, itálico e código), listas, citações e tabelas nativas editáveis, com o cabeçalho em
  negrito.
- **XLSX:** uma aba por tabela, na ordem do documento, com o nome do título de seção anterior. Cada valor fica numa célula de texto
  (nada vira fórmula, nem `=SOMA(...)`), e as células vazias mantêm a posição.
- **PDF:** gerado sem dependências, com as fontes-padrão Courier e Courier-Bold na code page 1252 (a mesma do banco, então os
  acentos saem certos). Tem quebra de linha e de página, e as tabelas ficam alinhadas em colunas.
- **Erros:** formato desconhecido ou ausente dá 400 com `formatosValidos`; formato incompatível dá 400 com `formatosExportacao`; e
  documento excluído ou inexistente dá 404. Em nenhum desses casos sai arquivo.
- Imagens do Markdown aparecem como `[imagem: texto alternativo]`. Nada é buscado fora da API.

### Importação e templates (issues #229, #230 e #246–#248)

`POST /api/Secretaria/Documentos/Importacao` (`secretaria.documentos.criar`, `multipart/form-data`) recebe um único `arquivo` (até 10 MB)
e o `modo`, e devolve `{ modo, markdown, avisos }`. **Nada é gravado:** o documento só entra no acervo quando o editor salva pelo
`POST /api/Secretaria/Documentos`, com o título e o tipo escolhidos. O arquivo é lido em memória e descartado, sem arquivo temporário.
Nome e conteúdo do arquivo não vão para os logs, e no diário HTTP o campo do arquivo é omitido.

- **DOCX:** títulos (pelos estilos Heading/Título e pelo nível de tópico), parágrafos com negrito e itálico, listas com marcador ou
  numeradas e tabelas do corpo. Cabeçalhos, rodapés, propriedades e imagens ficam de fora, e as imagens geram aviso.
- **XLSX:** uma seção `## nome da aba` por aba visível, com as linhas e colunas preenchidas em tabela e as células vazias mantidas.
  - Usa o valor em cache das fórmulas; nenhuma fórmula, macro ou referência externa é executada.
  - Fórmula sem valor salvo fica em branco e gera aviso. Abas ocultas ficam de fora e geram aviso.
  - Datas com formato de data saem como `dd/MM/yyyy`.
- **PDF:** usa a camada de texto nas páginas digitais e o reconhecimento de texto (OCR, Tesseract em português) nas páginas
  escaneadas.
  - Palavras com confiança abaixo de `Secretaria:Ocr:ConfiancaMinima` (padrão 60) saem como `palavra (?)` e geram aviso de revisão.
  - O Tesseract roda como processo local, com a imagem da página pelo stdin, sem serviço externo e com tempo limite por página. A
    imagem da API instala `tesseract-ocr` e `tesseract-ocr-por`.
  - Sem OCR disponível (`Secretaria:Ocr:Executavel` vazio ou ausente), as páginas escaneadas ficam de fora com aviso.
- **Modo `template`:** só a estrutura reutilizável, montada a partir de elementos reconhecidos. Nenhum valor da origem é copiado.
  - Ficam os títulos com cara de rótulo; título com dígitos, `@` ou longo demais vira `Seção N`.
  - Campos `Rótulo: valor` viram `**Rótulo:** {{rotulo}}`.
  - Tabelas mantêm só o cabeçalho e uma linha em branco. Cabeçalho com dado vira `Coluna N`.
  - Nas planilhas, as abas viram `Tabela N`, porque o nome da aba pode ter dado.
  - Parágrafos livres, linhas de tabela, itens sem rótulo, imagens, cabeçalhos, rodapés e abas ocultas são descartados.
  - Os avisos orientam a revisão sem repetir o texto de origem.
- **Erros** (com `motivo` em `ProblemDetails`):
  - `400`: arquivo ou `modo` ausente/inválido;
  - `413` (`limite`): mais de 10 MB, mais de 100 MB descompactados, mais de 2.000 entradas no pacote, mais de 200 páginas, mais de
    200.000 células ou texto acima do limite de um documento;
  - `415` (`formato`): extensão não suportada ou conteúdo que não corresponde a ela;
  - `422` (`protegido`, `corrompido`, `ilegivel` ou `tempo`): arquivo com senha, danificado, sem texto aproveitável ou conversão acima
    de 90 s.
- Caracteres fora da code page 1252 (emojis) são trocados para que o resultado possa ser salvo, com aviso.

## Permissões

As cinco permissões ficam no módulo "Secretaria" do catálogo. Na matriz inicial, só ADM, DIR, DIRA e SEC as recebem. No banco existente,
quem concede é a migration `AddSecretariaDocumentos`; no banco novo, o `DbSeeder`. Depois disso a fonte de verdade é o banco
([ADR-0017](architecture/adr/0017-gerenciar-cargos-e-permissoes-pelo-banco-com-rbac-dinamico.md)), e um perfil customizado pode
receber, por exemplo, só a consulta.

`secretaria.consultar` serve só para o frontend mostrar a tela da Secretaria. Ela não libera nenhum endpoint do acervo, então um perfil
que tenha só essa permissão recebe 403 ao tentar ler um documento.

## Auditoria

- **Banco.** O trigger `TR_secretaria_documentos_Historico` grava cada criação, alteração e exclusão em
  `secretaria_documentos_historico`. Cada linha tem operação, justificativa, título, tipo, tamanho do conteúdo, responsável e IP,
  lidos do `SESSION_CONTEXT` ([ADR-0004](architecture/adr/0004-auditar-exclusoes-logicas-com-trigger-e-session-context.md)). O texto do
  documento nunca é copiado. Uma escrita sem contexto de auditoria é recusada com o erro 50228. A identidade de runtime só lê o
  histórico (`DbPrivilegeAuditor.AuditTables`).
- **Diário HTTP.** `conteudo` não está na lista de campos revisados, então é gravado como `[campo não revisado omitido]`. Do título fica
  só o tamanho ([auditoria-http.md](auditoria-http.md)).
- **Logs.** Registram só o id do documento e do usuário.

## Testes

- `SecretariaTests` roda sem dependências externas. Cobre validação, hash, normalização, mapeamento, migration (trigger e
  concessões), política do diário HTTP e as leituras e permissões pela API em memória.
- `SecretariaSqlServerTests` (`RequiresSqlServer`) cobre criação idempotente com corrida, edição e exclusão com versão vencida,
  histórico sem o texto, trigger sem contexto e perfil só de consulta.
- `AuthorizationTests` e `PermissoesUnitTests` cobrem a matriz endpoint × perfil e o catálogo.
