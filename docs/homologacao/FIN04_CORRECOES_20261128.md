# FIN-04 — cartões, faturas e encargos

Referência do PO: 28/11/2026. Branch de desenvolvimento: validation.
**Implementação candidata; o caso real não está conciliado e o MVP permanece NO-GO.**

## Esclarecimento que substitui a interpretação anterior

São duas faturas, não um único saldo de R$ 414,57:

| Ciclo | Fechamento | Vencimento | Principal informado | Juros/encargos informados | Total | Pagamento informado pelo PO |
|---|---|---|---:|---:|---:|---|
| Outubro/novembro | 02/11/2026 | 09/11/2026 | R$ 2.600,00 | R$ 414,57 | R$ 3.014,57 | R$ 2.600,00 + R$ 414,57 em 02/11 |
| Novembro/dezembro | 02/12/2026 | 09/12/2026 | R$ 2.600,00 | R$ 411,89 | R$ 3.011,89 | antecipado em 27/11 |

Valores e quitações são declarações do PO, não verificação de extrato bancário.
As diferenças não foram classificadas automaticamente como IOF, multa ou outro produto.
O aplicativo registra contabilidade; não executa pagamentos no banco.

## Causas e correções implementadas

1. O pagamento antigo tentava abater o total da fatura em CreditCard.Outstanding,
   que controla principal/limite de compras. O teste reproduz o caso com limite de
   2.600 e total maior. O guard genérico de principal é preservado; o pagamento de
   fatura passa a separar principal e encargos, sem liberar compras acima do limite.
2. Alocação explícita: principal primeiro, encargos depois. Pagar encargos de uma
   fatura não reduz o principal de outra. Pagamento antes do fechamento é permitido
   até o valor devido, mantendo a restrição de saldo/cheque especial da conta bancária.
3. Flutter recarrega contas/versões antes do pagamento parcial seguinte, permite data
   civil de compra/pagamento e transmite o dia selecionado às 12:00 UTC.
4. O cache offline de faturas misturava cartões: teste vermelho reproduziu dois cartões
   na consulta de apenas um. O retorno agora é filtrado por cardId, inclusive no fallback.
5. Edição de compra exige versões de compra/cartão; altera descrição, categoria, valor
   e data. Reutiliza IDs das parcelas, reparte centavos e recalcula faturas não pagas.
6. Exclusão é lógica, confirmada e auditada. Não remove compras, parcelas, pagamentos
   nem histórico. Faturas com pagamentos preservam seus valores e parcelas históricos.
7. Conforme decisão expressa do PO, diferenças de histórico pago vão a uma fatura não
   paga do mesmo cartão. Créditos exigem principal devedor suficiente no destino;
   se não houver destino/saldo adequado, a operação é rejeitada sem movimentação bancária.
8. Juros/encargos têm lançamentos próprios e correções por deltas append-only. O
   original não é sobrescrito. Snapshot before/after, motivo e referências ficam auditados.
9. Totais legados sem respaldo nas parcelas/ajustes são rejeitados antes de pagar ou
   adicionar encargos: CARD_RECONCILIATION_REQUIRED. Não inferir nem duplicar juros embutidos.
10. Outbox usa MaintainResourceCommand para compatibilidade dos APKs anteriores;
    AuditEntries mantém o nome exato da nova operação. Correções complexas são online;
    falhas ambíguas preservam o operationId/payload para reenvio idempotente.
11. Removidos logs de compra que expunham valores/mensagens; erros seguros aparecem na tela.

## Migration 23 — revisão e validação isolada

`20261128180000_CreditCardInvoiceCorrections` adiciona ChargesAmount/ChargesPaidAmount,
ambos inicialmente zero, e CreditCardAdjustments. Não reclassifica automaticamente nenhum
lançamento histórico nem altera TotalAmount, PaidAmount, contas, compras ou pagamentos.
A tabela nova tem chave/FKs de tenant+usuário, RLS e FORCE RLS, e runtime somente
SELECT/INSERT. UPDATE/DELETE não são concedidos. Não cria role nem concede privilégios globais.

Up aplicado somente no PostgreSQL local 127.0.0.1:55432/rass_sprint1_tests nesta evidência.
Production permanece na migration 22 até a publicação compatível e a validação específica.
Backup anterior local: baseline-m22-before-fin04.dump,
SHA-256 7109C632438A3B9AD1EC3C252C20D6A5F3AB4B1EFC3704A1B9C962191AEB1615.

Down é bloqueado quando há ajustes/alocações. O teste real recusou o rollback mantendo
23 migrations, 26 ajustes, totais e FORCE RLS; a exceção prevista foi confirmada.
Backup antes do teste: baseline-m23-before-rollback-guard.dump,
SHA-256 5059B0119A8A4B5DA68670CE8F7C6FE7221A57D0A58AF3DC87567316F0D58C7E.
O guard lê tabelas do migrador com NO FORCE apenas dentro da transação de rollback;
na recusa, tudo é revertido. Nunca é um privilégio concedido ao runtime.
O arquivo infra/privacy/review/023_account_deletion_journal.sql é outro rascunho;
NÃO é esta migration EF e NÃO foi executado.

## Evidências executadas

- Build Release da solução: zero erros/avisos.
- Unitários .NET completos: 187 aprovados na execução registrada; arquitetura: 5/5.
- Integração completa com PostgreSQL/API: 185 aprovados, sem falhas/ignorados;
  Category=LiveAuth excluída explicitamente, sem repetir E17 ou autenticação real.
- Flutter: suíte completa anterior à última regressão de cancelamento, 100 aprovados;
  testes focados finais de cartões: 10/10. Análise estática limpa na execução registrada.
- Casos de banco: ciclos novembro/dezembro, total acima do limite, parcial/antecipado,
  versões, centavos, estorno lógico, créditos em fatura não paga, rollback, isolamento,
  UPDATE negado ao runtime e dois pagamentos concorrentes sem débito duplicado.
- Caso legado sintético: total sem lastro nas parcelas bloqueia pagamento e nova cobrança,
  preservando conta, fatura e razão. Nenhum assert financeiro foi removido.
- Logs/TRX e capturas: mobile/rassapp_controlefin/build/finalization-20261128 e
  mobile/rassapp_controlefin/build/fin03-isolated-20261127/results.

## Pendências reais e limites

A correção dos registros antigos do Nubank exige confirmação específica. A leitura anterior
mostrou compra/parcelas com valores diferentes e duas compras na mesma competência.
Não concluir que os IDs consultados correspondem à identidade atual do aparelho sem verificação.
Não inventar a data real de compra a partir do mês da fatura; datas de teste são sintéticas.
Não registrar novamente o pagamento de 2.600 já existente nem debitar 414,57/3.011,89 sem
conciliar conta, datas, parcelas, pagamentos e saldo de referência. Nenhum desses reparos foi aplicado.

Homologação Android das novas telas e da API compatível ainda deve registrar APK/hash/ambiente
na revisão efetivamente instalada. Testes unitários/PostgreSQL não substituem essa etapa.
A tabela nova contém dados pessoais financeiros e deve integrar o inventário do futuro adaptador
de exclusão de conta. Exclusão efetiva continua bloqueada; não declarar conformidade Play.

## Revisão final incremental

- Compilação API novamente aprovada, sem erros/avisos; EF confirmou ausência de drift.
- SQL EF 22→23 SHA-256: 9DA044A98AD06D15CB12F4EABFD2E7C7543A70865DE3C3216EB8D6711EDE827F.
- Teste novo reproduziu rejeição indevida na segunda edição de compra paga. Corrigido:
  o valor efetivo inclui os ajustes históricos já emitidos, e cada revisão/cancelamento
  aplica somente a diferença restante; a parcela paga original permanece preservada.
- Regressão focada final: 37 testes unitários aprovados, incluindo planejamento existente;
  nove casos PostgreSQL aprovados, agora com duas edições sucessivas da compra paga.
- Os contratos de persistência são obrigatórios; os doubles de planejamento rejeitam usos
  de cartões não previstos, em vez de oferecer implementação silenciosa em produção.
- Outbox permanece compatível com APKs anteriores; auditoria preserva o comando preciso.
- flutter analyze final retornou No issues found; não equivale a homologação Android.