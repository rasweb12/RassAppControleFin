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
Na etapa inicial, Production ainda estava na migration 22; a publicação da 23 está registrada abaixo.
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
## Publicação controlada do candidato 9569a18

- CI validation 46217400400 concluído com sucesso: 188 unitários .NET, cinco arquitetura,
  185 integrações PostgreSQL/API, 101 Flutter; análise estática limpa e APK debug CI gerado.
- Migration 23 aplicada em Production em 2026-11-29T02:52:57.757Z (UTC), após CI verde.
  Transação com guard da migration 22, timeout de lock 10s, timeout de execução 60s,
  comparação de contagem e digest de todas as 32 tabelas app preexistentes, exceto histórico EF.
  Quinze contas e quatro faturas preservadas. Digest conjunto original: 2ec0cc673ca6181ae86b5704fadc7499.
  Nenhuma linha financeira preexistente foi corrigida/excluída. Histórico EF agora tem 23 entradas.
- RLS/FORCE confirmados; runtime SELECT/INSERT true, UPDATE/DELETE false na tabela de ajustes.
- Snapshot adicional recusado por limite do plano. Snapshot snap-muddy-wind-b6kzjsw4 preservado;
  retenção PITR do projeto confirmada em 21600s. Ponto anterior à alteração: timestamp acima,
  LSN 0/36DE000. Não foi executada restauração nem removido backup/branch Neon.
- main avançou normalmente de 2c61ee5 para 9569a1828039ec301a3f9abda8c1a5bf537738ee,
  contendo somente 607b288 (rótulo estorno), 6be6f8c (contexto IA) e 9569a18 (FIN04).
- APK productionRelease 1.0.0+1 compilado e reempacotado sem cache; assinatura v2 RSA4096
  preservada, pacote com.rassapp.rassapp_controlefin, SDK 24/36, não-debuggable.
  SHA-256 BD7F2DCE23C4DF1E6AB2D8CE15783B03933BB9C8B129012D099B943E981B0B89.
  URL HTTPS Render e nova tela de correções confirmadas no código nativo empacotado;
  endpoint local 10.0.2.2:5080 ausente. Não houve acesso à Play Console.
- Homologação Android ainda pendente no momento deste registro; não equivale a aceite FIN04.
## Fechamento Android integrado — 29/11/2026

Candidato 9569a18, APK productionRelease assinado, API Render efetivamente live no mesmo SHA.
Atualizações install -r confirmadas em emulator-5554 e no celular autorizado (serial xg6…8pt4),
sem limpar dados, desinstalar ou repetir E17. O celular restaurou a sessão e o PO gerou o Insight;
a automação de toques físicos foi bloqueada por INJECT_EVENTS e nenhuma segurança foi alterada.
Os cenários financeiros novos abaixo foram executados no emulador, com a identidade sintética
já existente e recursos QA_FIN04_20261128 exclusivamente criados para este teste.

| ID | Cenário executado | Resultado | Evidência em build/finalization-20261128 |
|---|---|---|---|
| F04-A01 | Compra 2600 em 15/10, fechamento 02/11 e vencimento 09/11; juros 414,57 separados | APROVADO | fin04-fee-save-result.png e XML |
| F04-A02 | Pagamentos 2600 + 414,57 em 02/11; principal libera limite e juros não liberam crédito adicional | APROVADO | fin04-nov-partially-paid.png; fin04-nov-paid.png; razão PostgreSQL |
| F04-A03 | Compra 2600 em 15/11 + juros 411,89; total 3011,89 quitado antecipadamente em 27/11, antes de 02/12 | APROVADO | fin04-dez-early-payment-confirm.png; fin04-dez-after-request-settled.png; razão PostgreSQL |
| F04-A04 | Conciliação: saldo inicial 6026,46; exatamente três débitos somando -6026,46; saldo final zero | APROVADO | consultas PostgreSQL e android-fin04-results.json |
| F04-A05 | Compra não paga 100→120; mesma parcela recalculada; exclusão lógica confirmada; nenhum débito bancário | APROVADO | fin04-temp-edit-result.png; fin04-temp-cancel-result.png |
| F04-A06 | Compra paga 2600→2500: crédito -100 em janeiro; novembro preservado em total/pagamento 3014,57 e versão 5 | APROVADO | fin04-paid-edit-credit-confirm.png; fin04-paid-edit-credit-result.png; ajuste persistido |
| F04-A07 | Exclusão lógica após edição: crédito apenas do restante -2500 em janeiro; parcela paga original 2600 intacta | APROVADO | fin04-paid-cancel-confirm.png; fin04-paid-cancel-result.png; auditoria PostgreSQL |
| F04-A08 | Correção online sem rede: erro claro, nenhuma fila/alteração persistida; rede restaurada ao estado anterior | APROVADO | fin04-offline-error.png/XML; versão 2 e descrição original preservadas no servidor após reconexão/reinício |
| F04-A09 | Encerrar somente processo e reabrir sem limpar dados: sessão restaurada, novembro/dezembro Paid, janeiro zero | APROVADO | fin04-after-restart-loaded.png/XML; fin04-restart-evidence.json |

Recursos sintéticos: cartão 76d75422-4077-416f-ae42-e9a2353dd10f,
conta 597c429b-4b06-4ad0-a5b9-ad199ffb1532. Banco permaneceu zerado durante todos os
ajustes. Houve apenas os três pagamentos contábeis descritos; nenhum pagamento bancário real.
Datas de pagamento persistiram em 02/11 e 27/11 às 12:00 UTC, preservando o dia civil.
O caso real Nubank não recebeu ajustes automáticos; conciliação de identidade, competências,
compras e pagamentos antigos continua exigindo confirmação específica do PO.

Durante a automação, consultas imediatas exibiram estados anteriores à conclusão de requisições
assíncronas e alguns seletores expiraram. Não foram classificados como falha financeira sem
HTTP/correlação; os resultados finais acima foram conferidos na interface e no PostgreSQL.
A suíte integrada isolada também confirmou idempotência e dois pagamentos concorrentes.
Parcelamento e cenários adicionais não executados em Android continuam cobertos apenas nos
níveis indicados nos testes; não ampliar este aceite aos módulos ou cenários não verificados.

## IA e limites do aceite

Após autorização explícita para envio do contexto financeiro ao Gemini, o PO gerou um Insight
real no celular. Captura physical/fin04-ai-response.png confirma receitas 3007, despesas 568
com os valores do contexto e contas autorizadas; não houve resposta simulada.
A janela Render consultada não retornou logs correlacionáveis; o modelo/provedor exato dessa
requisição não foi confirmado por telemetria. Markdown literal no Dashboard permanece P2,
visível na captura. Não considerar previsões homologadas por este pedido de resumo histórico.

Exclusão efetiva da conta permanece sem adaptadores operacionais e sem homologação real.
Aceite final FIN04 pertence ao PO; o reparo do Nubank real está separado desta validação sintética.
**MVP NO-GO / Google Play NO-GO. Nenhum upload ou publicação na Play foi realizado.**