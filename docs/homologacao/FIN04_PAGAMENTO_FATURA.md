> Atualização PO de 28/11/2026: o esclarecimento das duas faturas substitui as hipóteses
> anteriores sobre saldo restante de R$ 414,57. Ver [correções e evidências atuais](FIN04_CORRECOES_20261128.md).
> Este documento preserva o histórico da investigação; não autoriza reparo automático de dados reais.
# FIN-04 — investigação local de pagamento de fatura

27/11/2026. Branch `validation`, base financeira ba389d50.
Estado: **P1 EM INVESTIGAÇÃO; causa da tentativa real ainda não comprovada**.
Nenhuma regra financeira da aplicação foi alterada nesta rodada.

## Evidência do PO e dados ainda necessários

Relato do PO sobre capturas Android: fatura dezembro/2026 de R$3.014,57,
PartiallyPaid, conta Nubank com saldo R$3.011,89 e erro “Saldo ou pagamento inválido”.
As quatro capturas não foram anexadas a esta rodada; a observação é registrada
como evidência manual informada pelo PO, sem afirmar inspeção independente delas.
PO confirmou conta Nubank e pagamento parcial de **R$3.011,89**. O valor informado
é igual ao saldo bancário exibido; não foi tentativa de pagar R$3.014,57 completos.
O caso exato R$3.011,89 já está entre os testes .NET/Flutter aprovados e não foi
reexecutado nesta atualização. Se o saldo bancário efetivo era esse e as demais
condições eram válidas, o débito deixaria a conta em zero, sem usar crédito.
Ainda não há identificação da conta/fatura por ID, requisição/correlação, saldo
bancário efetivo e Outstanding do cartão no instante da tentativa. O nome Nubank
sozinho não identifica univocamente uma conta. A diferença R$2,68 não comprova
insuficiência para o pagamento parcial. Só seria o restante se R$3.014,57 fosse o
saldo em aberto anterior, e não o total original antes dos pagamentos já feitos.

## Fluxo comprovado em código

- `_showPaymentForm` inicia com `invoice.openAmount`, mas usa o valor efetivamente
  digitado; `_pay` passa `input.amount` ao repositório.
- `payCreditCardInvoice` envia esse mesmo valor, conta, moeda e versões ao endpoint
  `POST /api/v1/credit-card-invoices/{id}/payments`.
- `PayCreditCardInvoiceCommand` valida versão da fatura/conta e moeda/estado.
  `invoice.RegisterPayment` compara o pagamento com TotalAmount - PaidAmount.
- `account.TryApply(-money.Amount)` verifica o valor solicitado contra saldo/limite
  da conta; `card.TryPay(money)` verifica esse valor contra Outstanding do cartão.
  Nenhum desses dois passos exige saldo bancário suficiente para o total original
  da fatura quando o pagamento solicitado é parcial.
- `CARD_PAYMENT_INVALID` / “Saldo ou pagamento inválido” reúne insuficiência da
  conta e inconsistência/insuficiência do saldo devedor do cartão. A mensagem sozinha
  não distingue as causas. `VERSION_CONFLICT` e `INVOICE_PAYMENT_INVALID` são outros caminhos.
- O handler confirma recibo/ledger/movimento somente ao final; a unidade EF usa
  transação e limpa o tracking ao encerrar. Rollback persistido não foi testado
  novamente, pois não há execução de PostgreSQL/migrations autorizada nesta ordem.

## Testes novos, com dados sintéticos

- .NET: `InvoicePaymentInvestigationTests`, **9/9 aprovados**.
  Pagamentos parciais R$1.000,00 e R$3.011,89 com total maior que saldo; fatura já
  parcialmente paga; quitação do restante; rejeição de valor acima do saldo ou em
  conta negativa sem crédito; distinção entre saldo bancário e limite do cartão;
  reenvio idempotente, payload divergente e versão desatualizada.
- Flutter: `invoice_payment_investigation_test.dart`, **2/2 aprovados**, com HTTP
  simulado/SQLite em memória. Payload preserva os valores parciais, moeda e versões;
  uma chamada por operação, sem fila pendente após sucesso.
- Análise estática do novo teste Flutter: aprovada, sem problemas (39,4 segundos).

A unidade .NET em memória executa o handler real, mas não simula rollback EF.
Em falha, os testes verificam ausência de commit/recibo/ledger/movimento; não afirmam
que os objetos rastreados em memória equivalem ao estado persistido após rollback.
Nenhum teste escreveu em Neon/Production ou utilizou os registros reais do PO.

## Conclusão e próxima evidência necessária

A hipótese “pagamento parcial é bloqueado pelo total da fatura” não se reproduziu
nos cenários locais. O valor real agora está confirmado e já foi coberto pelo teste.
Isso elimina a dúvida entre pagamento integral e parcial, mas não confirma qual
condição falhou no servidor. A leitura de AccountsAsync usa Account.Balance; ainda
é necessário correlacionar conta selecionada, estado efetivo e saldo devedor do
cartão com a tentativa rejeitada. A mensagem também pode vir de card.TryPay quando
o pagamento ultrapassa Outstanding, mesmo com saldo bancário suficiente.

Não foi identificada correção financeira comprovadamente necessária. Não alterar
regras com base apenas em CARD_PAYMENT_INVALID, liberar déficit em cartões/transferências,
reconstruir saldos ou editar faturas para mascarar a rejeição. Nenhuma nova chamada
Neon/Render/API, pagamento ou leitura de credenciais foi realizada nesta atualização.

FIN-04 continua aberto até causa confirmada e validação integrada.
FIN-03 também continua aberto; a migration está preservada e NÃO foi executada.

## IA e defeitos visuais reportados nesta ordem

Aceite PO atualizado: **resposta real observada no Android; validação técnica
complementar pendente**, sem reabrir E17. Não há prova nova do provedor nesta rodada.
Registrar como P2: Markdown literal no Dashboard, título truncado do Assistente e
entrada próxima à navegação Android. Nenhum redesenho/correção visual foi realizado.
