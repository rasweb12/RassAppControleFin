# FIN-03 — Despesas previstas e saldo realizado

Data: 27/11/2026. Base: a08e62a2e24973aae6d0fb099e519fe89ac3d0cb.
Estado: correção local; homologação integrada Android/API pendente.

## Causa comprovada

`FinanceRepository.createTransaction` enviava `Posted` independentemente da data.
O formulário não permitia distinguir pagamento de previsão. No backend,
`FinanceMutationHandlers` aplica somente `PostedDelta` ao saldo, e `Account.TryApply`
limita o saldo negativo ao cheque especial configurado. O PostgreSQL reforça esse
limite com `CK_Accounts_Balance`. Não é necessário alterar essa regra ou o schema
para cadastrar despesas futuras como `Pending`.

## Correção e limites

- Despesas futuras são enviadas e armazenadas como `Pending`, sem débito realizado.
- Despesas atuais/passadas permitem seleção entre paga e pendente.
- A interface distingue Prevista, Pendente, Paga e Cancelada.
- A criação exibe projeção BRL negativa e aviso de insuficiência sem bloquear o formulário.
- O cache offline aplica apenas diferenças realizadas na criação, edição e cancelamento.
- Edições sem diferença realizada preservam a versão da conta, como no backend.
- A fila mantém o identificador da operação durante o envio após reconexão.
- Despesas pagas podem gerar saldo negativo dentro do limite configurado da conta.
  Pagamentos além desse limite continuam sujeitos à validação existente da API.
- Não há efetivação automática pelo vencimento, nem conversão de registros existentes.
- Transferências, cartões, parcelas, recorrências, Auth e E17 não foram modificados.

## Evidências locais

- Build Release da API: aprovado, zero avisos e erros.
- `dotnet test` filtrado por ExpenseStatusTests e FinanceDomainTests: 32/32 aprovados.
- `flutter test --no-pub --reporter expanded test/fin03_expense_test.dart test/offline_finance_store_test.dart`: 30/30 aprovados.
- `flutter analyze --no-pub`: aprovado, No issues found (6,2 segundos).
- `git diff --check`: aprovado.

Os testes utilizam domínio em memória, SQLite em memória e HTTP simulado.
Cobrem saldos positivo, zero, insuficiente e negativo, previsão/pagamento,
edição de status, cancelamento pendente, seleção de data futura, aviso BRL,
versão da conta e reconexão sem reenvio da mesma operação na fila testada.
Não constituem comprovação de API/PostgreSQL real, reinício Android ou conciliação
com snapshot real do servidor.

## Encaminhamento à Homologação

Em ambiente autorizado e com dados exclusivamente sintéticos, verificar no Android:
1. Conta sem saldo: criar despesa futura e conferir Prevista sem débito realizado.
2. Editar a data e registrar pagamento explicitamente; conferir débito único.
3. Conta com limite configurado: conferir pagamento com saldo negativo permitido.
4. Criar previsão offline, reconectar e verificar um único registro remoto.
5. Reiniciar e conferir status, saldo e persistência, sem limpar dados ou sessão.

Não foram executados acesso a Production, migrations, push, merge, deploy,
instalação Android ou alterações em dados existentes. MVP permanece NO-GO.
