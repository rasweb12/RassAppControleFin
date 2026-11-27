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

## Complemento autorizado pelo PO — déficit contábil e revisão DevSecOps

Este complemento substitui a limitação da primeira entrega que condicionava toda
saída paga ao cheque especial. Base do novo incremento: ed09faa1003188e5ea6353953c402987ca4564f0.

### Causas confirmadas e correções

1. **BALANCE_INVALID**: o handler utilizava `Account.TryApply` para despesas,
   transferências e cartões. A constraint PostgreSQL também exigia saldo maior ou
   igual ao negativo do cheque especial. O novo caminho `TryApplyTransaction`
   permite déficit contábil de despesas comuns somente em Bank/Wallet, respeitando
   precisão, limite monetário e arquivamento. Receitas positivas podem recompor um
   déficit existente. Não aumenta `OverdraftLimit`; transferências e cartões mantêm
   `TryApply`. Contas Investment conservam as restrições anteriores.
2. **Posted convertido implicitamente**: o diálogo modificava o status na abertura
   e o repositório normalizava toda data futura, inclusive em edição descritiva.
   Agora o status original é preservado quando o dia e o status não mudam. Escolher
   novamente a mesma data não altera o status; mudar explicitamente para uma data
   futura torna a despesa prevista. Alternâncias explícitas usam a diferença entre
   o efeito realizado anterior e o novo, sem débito/estorno em alteração descritiva.
3. **Reversões e reenvios**: os handlers de criação, edição e cancelamento mantêm
   controle de versão, escopo, ledger e recibos. As regressões exercitam reenvio do
   mesmo operationId, rejeição de payload divergente e ausência de lançamento
   contábil extra em cancelamento/replay ou alteração sem impacto financeiro.
4. **Projeção unitária**: o formulário recebe transações do tenant autenticado e
   calcula saldo realizado + receitas Pending - despesas Pending - nova despesa.
   O corte é o dia escolhido ou hoje para datas passadas, inclusivo, com pendências
   vencidas. Filtra conta/moeda, exclui Posted, Cancelled e transferências e evita
   duplicidade do mesmo id. Soma em centavos. A interface distingue projeção de
   dinheiro disponível e informa quando só há estimativa unitária por falta de
   dados. Os valores carregados constituem um snapshot, não uma garantia de saldo
   futuro ou crédito disponível. Não são criados compromissos de cartão em paralelo.

### Alteração de schema preparada, NÃO executada

`20261127120000_ExpenseAccountingDeficit` (migration 22) altera exclusivamente
`CK_Accounts_Balance`, mantendo saldo/limite monetários e restrições de Investment.
Não possui DML, novas tabelas, concessões, alterações de RLS ou mudança de limites.
Snapshot e modelo alvo imutável acompanham a migration. O rollback não apaga dados:
recusa voltar à constraint antiga enquanto existirem déficits incompatíveis.

A API com a nova regra depende dessa constraint. **O banco atual continua impedindo
saldo abaixo do cheque especial enquanto a migration não for aprovada, aplicada e
validada separadamente.** Não publicar apenas a API esperando que o schema se ajuste.
A validação da constraint exige lock de ALTER TABLE; a janela deverá ser revisada antes de qualquer aplicação. A aplicação em PostgreSQL descartável e a verificação efetiva de ACL/RLS permanecem
pendentes; os testes de metadata abaixo não as substituem.

### Validações e limites da evidência

- Testes financeiros .NET: 39/39 aprovados (ExpenseStatusTests, ExpenseMutationTests,
  FinanceDomainTests), incluindo handlers reais com unidade/recibos em memória.
- Testes Flutter: 37/37 aprovados (fin03_expense_test.dart,
  fin03_complement_test.dart, offline_finance_store_test.dart), com SQLite em memória
  e transporte HTTP simulado; cobrem fila, versão e edição paga de data futura.
- `flutter analyze --no-pub`: aprovado, sem problemas, 6,6 segundos.
- API `dotnet build ... -c Release --no-restore`: aprovado, 0 avisos/0 erros.
- ExpenseSchemaTests: 2/2 aprovados; validam metadata,
  snapshot, modelo alvo e operações Up/Down sem abrir conexão nem executar SQL.
- A primeira rodada dos novos testes Flutter encontrou três fixtures sem a
  transação sintética no cache. A preparação foi corrigida sem remover asserts;
  a rodada final acima passou. Dois avisos de estilo também foram corrigidos.

### Arquivos e justificativa

- Domain/Account.cs e Application/FinanceMutationHandlers.cs: separar contabilidade
  de despesas comuns do controle de crédito de transferências/cartões.
- FinanceConfigurations.cs, migration 22/Designer e AppDbContextModelSnapshot.cs:
  preparar compatibilidade da constraint e metadata imutável para revisão.
- Flutter finance_repository.dart e finance_home_shell.dart: preservar status pago,
  reconhecer alterações explícitas de data e carregar pendências já existentes.
- Flutter finance_forms.dart e expense_projection.dart: projeção consolidada,
  indicação de déficit e fallback informativo sem bloquear lançamento.
- ExpenseStatusTests.cs, ExpenseMutationTests.cs, ExpenseSchemaTests.cs e
  fin03_complement_test.dart: regressões de domínio/handlers/schema/projeção/widget.

### Encaminhamento DevSecOps e Homologação

Revisar o novo diff e a migration preparada. Depois de autorização específica para
preparar o schema em banco descartável, manter os seis cenários anteriores e somar:
edição apenas descritiva de uma despesa Posted de data futura; mudança explícita
de data/status com estorno único; déficit Bank e Wallet sem mudança do cheque
especial; transferência/cartão continuando restritos; projeção consolidada com
receita/despesa pendentes, período inclusivo e exclusão de efetivadas; persistência
após reinício e reconexão Android com um único registro remoto por operação.

Nenhuma consulta ou alteração remota, migration executada, dado real alterado,
APK instalado, login repetido, push, merge ou deploy neste incremento.
E17 e os três documentos locais preexistentes foram preservados.
FIN-03 permanece aberto; MVP NO-GO.

## Correção final — Account.UpdateDetails

Base: 32c8e30fd20618bd23aee467c8430825ef219d57. Correção local autorizada pelo PO.
FIN-03 permanece P1 aberto, sem aceite integrado ou autorização de publicação.

### Causa e regra corrigida

`UpdateDetails` exigia `Balance >= -OverdraftLimit` para qualquer alteração, mesmo
quando apenas dados cadastrais eram editados e o limite não mudava. Também atribuía
nome, tipo e limite antes de lançar a exceção, deixando o objeto parcialmente alterado.

Agora, uma conta cujo tipo de destino é Bank/Wallet aceita déficit contábil na edição
cadastral se o limite de crédito permanecer igual ao existente. O saldo nunca é
alterado por `UpdateDetails`. A troca explícita entre Bank/Wallet preserva essa regra.
Se o limite for alterado, mantém-se a restrição financeira anterior. Se o tipo de
destino for Investment, `Balance >= -OverdraftLimit` continua obrigatório, inclusive
na conversão de Bank/Wallet. Não há aumento automático de limite.

Todas as validações e normalizações, incluindo a próxima versão, são calculadas
antes das atribuições. Entradas inválidas deixam nome, tipo, subtipo, instituição,
participação no patrimônio, limite, saldo e versão intactos. Editar com sucesso
avança a versão uma vez, sem novo débito, crédito ou lançamento no ledger.

### Arquivos deste incremento

- `src/RassAppControleFin.Domain/Entities/Finance/Account.cs`: regra cadastral e
  validações antes de alterar o objeto; sem mudança em TryApply/TryApplyTransaction.
- `tests/RassAppControleFin.UnitTests/AccountDetailsDeficitTests.cs`: Bank/Wallet
  negativos, limites inalterados, conversão de tipo, Investment e falha atômica.
- `tests/RassAppControleFin.UnitTests/ExpenseMutationTests.cs`: handler cadastral
  com déficit, ledger vazio, replay do recibo e rejeição de payload/versão divergente.
- `tests/RassAppControleFin.IntegrationTests/ExpenseSchemaTests.cs`: geração local
  e verificação do SQL Npgsql 21→22, com conexão mantida fechada.
- Este documento: evidência e roteiro de regressão para revisão.

### Testes executados

1. `dotnet test tests/RassAppControleFin.UnitTests/RassAppControleFin.UnitTests.csproj -c Release --no-restore --filter 'FullyQualifiedName~AccountDetailsDeficitTests|FullyQualifiedName~ExpenseStatusTests|FullyQualifiedName~ExpenseMutationTests|FullyQualifiedName~FinanceDomainTests' --nologo --verbosity quiet`
   Resultado: **58/58 aprovados**, incluindo as regressões financeiras existentes.
2. `dotnet test tests/RassAppControleFin.IntegrationTests/RassAppControleFin.IntegrationTests.csproj -c Release --no-restore --filter 'FullyQualifiedName~ExpenseSchemaTests' --nologo --verbosity quiet`
   Resultado: **3/3 aprovados**. Metadata, snapshot, modelo alvo, rollback e SQL
   gerado em memória. Sem fixture PostgreSQL, abertura de conexão ou execução SQL.
3. API Release: aprovado, 0 avisos/0 erros (8,66 segundos).
4. `git diff --check`: aprovado.

Não houve alteração Flutter nem nova execução da suíte Flutter nesta etapa.
As aprovações anteriores permanecem preservadas, inclusive E17.

### Compatibilidade e prontidão

A migration `20261127120000_ExpenseAccountingDeficit`, seu Designer, o snapshot e a
configuração EF permanecem inalterados. O SQL EF 21→22 foi gerado em memória com
histórico no schema app. Os testes confirmam a troca da constraint e o registro no
histórico, sem UPDATE/DELETE/TRUNCATE, GRANT/REVOKE ou desativação de RLS.
Nenhuma migration foi executada, inclusive em banco isolado.

**Pronto para revisão DevSecOps e preparação da homologação, não para aceite final.**
Após revisão e autorização específica para PostgreSQL descartável, acrescentar aos
cenários integrados: editar Bank/Wallet em déficit sem mudar saldo ou limite;
reiniciar e conferir persistência; repetir o mesmo operationId sem novo ledger ou
avanço de versão; rejeitar versão antiga; rejeitar conversão Investment incompatível
e redução de limite incompatível, sem alteração parcial dos dados.

Os riscos residuais continuam sendo a validação efetiva da constraint/RLS no
PostgreSQL e os cenários integrados Android/API. Não houve acesso a Production,
modificação de dados reais, login, instalação de APK, push, merge ou deploy.
Os três documentos locais preexistentes foram preservados fora deste incremento.
