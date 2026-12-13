# Sprint 21 — CTA-01 e TRX-01 — candidato local
Data: 04/12/2026.

## Estado e isolamento
- Baseline do MVP aceita pelo PO: main/d0b34ab, preservada.
- Branch de trabalho: codex/sprint21-accounts-transactions, criada a partir de validation/4e9d70f.
- O incremento desta sprint contém somente arquivos financeiros, testes relacionados e este relatório.
- Os commits administrativos ancestrais NÃO estão autorizados por esta entrega: para futura integração,
  revisar/aplicar somente o commit candidato da Sprint 21, não fazer merge da branch inteira.
- Admin.Web/Presentation.Shared, Flutter theme, dados reais e infraestrutura não foram alterados nesta sprint.
- Os três documentos locais de homologação e PRONTIDAO_GOOGLE_PLAY.md preexistentes ficam fora do commit.
- Versão 1.1.0 continua proposta: pubspec/versionCode e artefatos Production do MVP não foram substituídos.

## Implementação
CTA-01:
- Toque no card abre AccountDetailsPage; o card conserva saldo/identidade e ganha menu contextual
  para a manutenção existente. Contas locais ainda sem sincronização não oferecem ações incompatíveis.
- Nome, instituição, tipo, moeda e saldo atual vêm da conta retornada pela API candidata.
- Busca, período civil inclusivo no seletor (enviado como UTC, fim exclusivo), tipo e paginação.
- Tipos: todos, receitas, despesas, abertura, lançamentos, transferências, ajustes, estornos,
  pagamentos de fatura e não contabilizados.
- Histórico e saldo após cada registro vêm do ledger, não da soma do endpoint de transações.
- Entradas/saídas do filtro consideram todos os resultados filtrados, não apenas a página.
- Totais contábeis e histórico do período completo ficam separados dos filtros da lista, conforme rótulos.
- Ações existentes de receita, despesa e transferência priorizam a conta escolhida no formulário,
  carregando as versões atuais. Arquivamento/reativação/edição reutilizam os fluxos existentes.

TRX-01:
- Bottom sheet existente extraído e completado com conta, categoria, data, status e origem/destino.
- Apresentação rolável, SafeArea, valores BRL e fonte ampliada/tela estreita cobertos por testes.
- Editar/estornar somente lançamento comum não cancelado, sincronizado e com versão válida.
- Transferências continuam sem edição. Nenhuma exclusão física foi criada.
- Aberturas e pagamentos de fatura abrem consulta de registro contábil, sem editar/excluir diretamente.
- Nos registros vinculados, o contexto contábil mostra delta/saldo/data; os dados do lançamento
  são explicitamente seu cadastro atual, pois o ledger não contém cópias históricas de descrição/categoria.
- Nomes de contas/categorias utilizam os catálogos carregados; identificadores permanecem como fallback,
  sem inventar nomes quando o catálogo não contém a referência.

## Contrato e contabilidade
GET /api/v1/accounts/{id}/statement
Parâmetros: from/to UTC obrigatórios, search, kind, page (padrão 1), pageSize (padrão 30, máximo 100).
Permissões Accounts.Read + Transactions.Read; mesma autenticação, tenant e vínculo financeiro existentes.
A implementação usa a transação de leitura RepeatableRead e RLS já existentes, sem acesso administrativo.

- Data de contabilização: LedgerEntries.CreatedAt, utilizada para reconstruir o saldo.
- Data financeira: obtida da transação, transferência ou movimento de cartão vinculado, quando disponível.
- Não há campos novos ou datas presumidas de compensação/vencimento.
- Saldo do ledger completo é comparado ao saldo autoritativo; divergência é exibida, sem ajuste automático.
- Fechamento do período = saldo anterior + aberturas no período + entradas - saídas.
- Receitas/despesas contábeis usam os deltas vinculados, incluindo ajustes e estornos.
- Transferências alteram caixa, não receitas/despesas. Pagamentos de fatura estão nas saídas,
  destacados separadamente, sem contabilizar novamente como despesa.
- Totais contábeis por data de contabilização não são apresentados como idênticos aos indicadores
  do Dashboard por data financeira/estado atual. Não foi alterada a fórmula da Taxa de Economia.
- Cada consulta pertence a uma conta/moeda; moedas diferentes não são somadas.
- Pending vem separado por data financeira, sem efeito em saldo/histórico contabilizado.
- O histórico é ordenado por contabilização e ID para desempate estável.

## Cache e erros
- Cache reaproveita CachedResources existente, isolado por subject, tenant, conta, período,
  filtro e página. Não houve alteração do schema Drift ou PostgreSQL.
- Offline retorna apenas consulta previamente salva e identifica explicitamente data/desatualização.
- Sem cache exato, exibe indisponibilidade. Não fabrica extrato com transações soltas.
- 403/404 não são mascarados por fallback de cache.
- O snapshot salvo não incorpora alterações posteriores ou operações locais ainda não sincronizadas.
- A API Production ainda não contém o endpoint candidato; não gerar/distribuir APK apontando
  para Production como se a integração já estivesse disponível.

## Defeitos confirmados e corrigidos
1. Flow=Transfer: teste focado reproduziu rejeição pelo validador, embora o read store já tratasse
   transferências. Validador alinhado, teste de regressão aprovado. Nenhuma mutação de transferência alterada.
2. Layout do novo detalhe em 320px/fonte 2x: overflow reproduzido; métricas adaptadas para
   rótulo e valor empilhados. Valores permanecem íntegros.
O TRX inicial transfer-filter-before.trx é preservado como evidência da reprodução, não como resultado final.

## Validação executada
| Suíte | Aprovados | Falhas finais |
|---|---:|---:|
| Unitários/regras financeiras .NET relacionados | 72 | 0 |
| HTTP/API, sem banco, incluindo 401 do novo endpoint | 21 | 0 |
| Arquitetura .NET | 5 | 0 |
| Flutter: extrato, detalhes, offline, FIN-03, FIN-04, pagamentos e estorno | 61 | 0 |
| Total destas suítes | 159 | 0 |

Build API Release: aprovado, 0 erros/avisos. Projeto de integração com o novo teste: compilado.
flutter analyze final: No issues found, resultado terminal verificável.
Testes usam fixtures/transporte sintéticos; widgets não equivalem a testes em dispositivo Android.
Não foram repetidos os 499 testes históricos nem testes do Admin como aceite desta sprint.

Evidências ignoradas pelo Git em artifacts/sprint21:
- sprint21-financial.trx, sprint21-api.trx, sprint21-architecture.trx;
- flutter-final.log, flutter-analyze-final.log;
- transfer-filter-before.trx e logs intermediários preservados para rastrear correções.

## Bloqueios e limitações
**PostgreSQL integrado: BLOQUEADO, não aprovado.**
O teste AccountStatementReadTests foi preparado e compilado para verificar ledger real,
pagamento idempotente, estorno, transferências, paginação e isolamento entre usuários/tenants.
A inspeção somente de metadados das configurações mostrou que admin/runtime não apontam
para o mesmo banco dedicado; nenhum valor de credencial foi exibido e nenhuma conexão foi aberta.
A revisão automática recusou a execução por risco de usar conexões não confirmadas como isoladas
e alcançar banco remoto/Production. A ação não foi executada nem contornada.
É necessário disponibilizar um PostgreSQL isolado com schema compatível e conexões corretas.
Migrations permanecem proibidas; qualquer preparação que as exija depende de nova decisão do PO.

**Android/API E2E: NÃO EXECUTADO.**
Depende do backend candidato com banco isolado. Não há evidência nova de dispositivo,
instalação, APK/AAB ou API Production atualizada nesta entrega.

A leitura materializa o ledger e os vínculos da conta para reconciliar/paginar; volume elevado
ainda não foi medido. Não foi criado índice/migration para otimização sem evidência.
Não foram alterados dados Nubank, Provider Auth, Neon, Render, Admin.Web ou configurações de Production.

## Arquivos do incremento
- src/RassAppControleFin.Application/Features/Finance/AccountStatement.cs
- src/RassAppControleFin.Application/Features/Finance/FinanceQueryHandlers.cs
- src/RassAppControleFin.Contracts/AccountStatementContracts.cs
- src/RassAppControleFin.Infrastructure/Persistence/AccountStatementReadStore.cs
- src/RassAppControleFin.Infrastructure/DependencyInjection.cs
- src/RassAppControleFin.Api/Finance/AccountStatementEndpoints.cs
- src/RassAppControleFin.Api/Finance/FinanceEndpoints.cs
- mobile/rassapp_controlefin/lib/features/finance/account_details_page.dart
- mobile/rassapp_controlefin/lib/features/finance/account_statement_repository.dart
- mobile/rassapp_controlefin/lib/features/finance/transaction_details_sheet.dart
- mobile/rassapp_controlefin/lib/features/finance/finance_repository.dart
- mobile/rassapp_controlefin/lib/features/home/finance_home_shell.dart
- mobile/rassapp_controlefin/test/account_statement_test.dart
- tests/RassAppControleFin.UnitTests/AccountStatementTests.cs
- tests/RassAppControleFin.UnitTests/TransactionTransferFilterTests.cs
- tests/RassAppControleFin.IntegrationTests/ApiTests.cs
- tests/RassAppControleFin.IntegrationTests/Database/AccountStatementReadTests.cs
- docs/homologacao/SPRINT21_CONTAS_TRANSACOES.md

## Parecer
Candidato local implementado e testado nas suítes acima, pronto para revisão.
CTA-01/TRX-01 não são declarados homologados de ponta a ponta.
Sem push, merge, deploy, migrations ou modificações de dados reais.
O aceite do MVP Android 1.0.0 permanece preservado.

## Validação PostgreSQL e APK — 04/12/2026
- Revisão funcional do APK: `60314cf899e0c4e64fced1a9231dce19fb1ee9d3`; branch `codex/sprint21-accounts-transactions`.
- Cluster novo PostgreSQL 18.7: **127.0.0.1:55461 / rass_sprint1_tests**, `listen_addresses=127.0.0.1` confirmado via SQL. Sem instalação de serviço, cópia de banco ou credenciais Neon. Credenciais descartáveis independentes guardadas localmente com DPAPI, fora do Git.
- Aplicadas **23 migrations existentes**, somente no banco vazio. Nenhuma migration criada/alterada. Conexão EF explicitamente definida por processo, sem fallback para user secrets. Bootstrap ajustado para reproduzir concessões temporárias do CI; falha inicial preservada nos logs privados, sem mudar migrations.
- Runtime NOSUPERUSER, NOBYPASSRLS, NOCREATEROLE, NOCREATEDB. **33 tabelas com RLS**; acesso real através da role runtime nos testes.
- **2/2 testes PostgreSQL aprovados**, sem skips. Não repetidos os 159 testes anteriores; apenas o teste PostgreSQL existente reexecutado com a cobertura adicional.
- Teste 1: abertura 1000/200, despesa 100, transferência 50, estorno 100, pagamento 50 com reenvio idempotente, pendente 30 sem débito; saldo final 900/250; paginação/totais; Bob mesmo tenant e Carol outro tenant sem acesso à conta.
- Teste 2: abertura 1000, receita 300, despesa 100 ajustada para 80: saldo 1220. Histórico completo e totais independentes de página/filtro. Data financeira setembro/2026 preservada, contabilização atual separada; intervalo histórico e abertura posterior conferidos.
- HTTP in-process: GET statement **200**, JSON reconciliado (saldo 1220, receitas 300, despesas 80); outro usuário **404** e tenant sem vínculo **403**. Apenas autenticação simulada no host de testes; membership, permissões, handler, RLS e banco reais. Nenhum bypass na API ou APK.
- Evidências: `artifacts/sprint21/sprint21-postgresql.trx`, `sprint21-postgresql-expanded.trx`, `postgresql-isolation.txt`, `apk-build.log`, `homologation-candidate.json` (artefatos ignorados no Git).
- APK: `artifacts/sprint21/app-homologation-debug-s21-60314cf.apk`; **com.rassapp.rassapp_controlefin.homologation**, **1.1.0-homologation+2**, Android Debug verificado, minSdk24/targetSdk36.
- SHA-256: **5E571981AA97FFCC34150D1B8C29EFB944AECBF5B7C32C5AEB1686E03ACCABE1**.
- API_BASE_URL compilada: **http://10.0.2.2:5080**. API permanente e Auth sintético Android não iniciados nesta rodada: teste HTTP usou TestServer em processo. Disponibilizar esses componentes locais antes da homologação interativa; não usar Production como substituto.
- APK não instalado nesta rodada. Navegação, visual e offline Android **PENDENTES**; testes PostgreSQL não equivalem a aceite Android. Nenhum defeito funcional identificado nesta validação.
- Alterações adicionais: somente teste de integração e este relatório. Cluster e dados sintéticos preservados. Production, main, Admin.Web, Neon, Render e documentos preexistentes de outras sessões intocados. Sem push, merge ou deploy.
