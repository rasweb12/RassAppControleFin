# Fechamento local dos bloqueios — 27/11/2026

Branch de trabalho: validation, base 84cb9f1. Main preservada em ba389d50.
Não houve consultas/chamadas remotas, migrations, alteração de Neon/Render,
exclusão de branches, push, merge, build/instalação Android ou publicação.

## FIN-04 — impossibilidade de atribuir a causa com os registros disponíveis

Valor confirmado pelo PO: Nubank, pagamento parcial R$3.011,89; saldo exibido igual.
Os cenários locais já aprovados para esse valor não foram repetidos.

Inspeção sanitizada dos arquivos locais api.stdout.log e postgres.log em
`%TEMP%/rass-homolog-13fc68f-20261111`: nenhum registro de CARD_PAYMENT_INVALID
ou do endpoint de pagamento identificado. O arquivo da API tem última alteração
em 22/11/2026 04:35:04 UTC; não documenta a tentativa Android relatada de 27/11.
Não há ID de conta/fatura, saldo efetivo, Outstanding ou correlação recuperáveis
nesses registros para decidir entre account.TryApply e card.TryPay.

**Critério documental concluído: impossibilidade de diagnóstico causal registrada.**
FIN-04 permanece aberto; isso não é aceite nem prova de rejeição legítima. Não foram
alteradas validações financeiras, faturas ou saldos e não foi feito novo pagamento.

## FIN-03 — cenários preparados, não executados

| Cenário | Estado nesta rodada |
|---|---|
| Saldo100, despesa futura150, realizado100/projetado-50 | Preparado; execução integrada bloqueada |
| Efetivar e obter realizado-50 sem débito repetido | Preparado; depende de schema22 autorizado |
| Editar valor/status/descrição com concorrência | Preparado; candidato inclui UpdateDetails e preservação Posted |
| Cancelar/estornar somente o impacto efetivado | Preparado; usar fixtures independentes |
| Reiniciar, offline, reconectar e não duplicar | Preparado; instalação e escrita permanecem bloqueadas |
| Projeção consolidada e valores negativos coerentes | Preparado; comparar Dashboard/conta/pendências |

Roteiro existente em FIN03_DESPESAS_PREVISTAS.md preservado. Nenhuma migration
foi repetida, executada ou reclassificada como validada no PostgreSQL real.

## IA — cadeia técnica revisada, sucesso real sem correlação recuperável

Fonte atual: FinancialAssistantPage → FinanceRepository.askFinancialAssistant →
AuthController.postAuthenticated('/api/v1/ai/ask') → endpoint com TransactionsRead →
FinanceContextService (usuário autenticado + tenant resolvido) → snapshot financeiro
em transação de leitura → AiOrchestrator → GeminiAiProvider → resposta apresentada.
O provedor configurado pela DI é Gemini. Não foi identificado fallback que invente
uma resposta local nesse caminho. Isso descreve o candidato, não prova a revisão
que efetivamente respondeu às capturas.

Nos logs locais acima há três correspondências antigas de AI_UNAVAILABLE, linhas
127/130/131 da API; nenhuma resposta de sucesso correlacionável à observação recente.
A correlação 0HNQ0182PQ1RJ:00000001 e HTTP503 pertencem ao histórico E14, não à
resposta recente do PO. Não reatribuir esses dados a outro ambiente ou tentativa.

**Resposta real observada no Android preservada como aceite do PO.** Falta comprovar
com evidência do mesmo request a autenticação, versão publicada e resposta do
provedor. Não houve nova chamada IA, envio de dados financeiros ou leitura de chave.
P2 Markdown do Dashboard/título/campo do assistente continuam registrados, sem redesign.

## Privacidade — pedido autenticado implementado localmente

Novos GET/POST `/api/v1/account/deletion-request` exigem autenticação e rate limit.
O handler usa exclusivamente o subject autenticado, sem alvo recebido do cliente,
e exige confirmação EXCLUIR. Resposta POST202 informa **Pending**, nunca Completed.

O armazenamento preparado usa apenas leitura e INSERT na auditoria já existente,
com escopo app.user_id transacional, TenantId NULL, verificação da runtime e
SQL parametrizado. O pedido pendente da mesma identidade reutiliza o protocolo;
lock transacional evita inserções simultâneas por esse caminho. Não há DELETE,
revogação de sessão, alteração de RLS/ACL/roles, tabela nova ou migration.
**A persistência e o lock no PostgreSQL não foram executados/testados nesta rodada.**

Flutter: acesso em Segurança da conta → Privacidade e exclusão; confirmação por
digitação; cancelamento sem envio; erro sem falso sucesso; consulta após resposta
perdida; protocolo pendente recuperado sem outro POST. Mantém sessão e dados.

Novas evidências locais:
- AccountDeletionRequestTests: 8/8 aprovados, handler real e armazenamento em memória.
- AccountDeletionEndpointTests: 2/2 aprovados, API TestServer e negação anônima;
  não equivalem a teste de JWT real ou persistência PostgreSQL.
- account_privacy_page_test.dart: 4/4 aprovados, transporte simulado.
- Análise estática dos três arquivos Flutter afetados: sem problemas (10,5s).
- Compilação Release API: aprovada, 0 avisos/0 erros (15,27s); nenhuma migration no build.
- A primeira rodada detectou consulta opcional com Success(null); corrigida para
  SuccessOptional existente. Dois avisos de estilo corrigidos sem alterar regras.

Política e página externa preparadas, **não publicadas**, em
`docs/publicacao/pages/privacidade.html` e `exclusao.html`. Contato, domínio,
retenção/backups e termos de processamento não foram inventados.

**Privacidade permanece parcial:** falta o processamento efetivo do pedido,
remoção dos dados associados e identidade do provedor, confirmação de conclusão,
canal externo ativo e testes integrados autorizados. A solicitação preparada não
substitui a exclusão e não torna o app conforme à Play. Não usar a runtime restrita
como credencial administrativa para executar a eliminação. Nenhuma conta foi apagada.

## Git, instalação e parecer

Inventário nominal em ORGANIZACAO_GIT.md. Main e as três branches antigas continuam
preservadas; nenhuma tag ou worktree removida. Os três documentos históricos locais
e o relatório Play preexistente não foram incluídos no checkpoint desta correção.

Preparação de instalação, sem execução: após autorização e revisão do candidato,
conferir commit, assinatura, packageId, endpoint e SHA256; confirmar emulador correto;
atualizar preservando dados, sem uninstall/pm clear/clean. Testes de escrita somente
com conta/banco sintéticos autorizados. Instalação física apenas depois de aceite
no emulador e autorização específica do PO, identificando o serial correto.
O AAB técnico ba389d50 permanece intacto e NÃO contém o novo fluxo de privacidade.
Não gerar um APK como se as mudanças locais já estivessem aprovadas no main.

**Parecer: avanço local verificável; FIN-03, FIN-04, IA técnica e privacidade ainda
não encerrados. MVP NO-GO. Google Play manual exclusiva do PO.**
