# Exclusão de conta — processador local preparado

Data: 27/11/2026. Base: validation / c6b04974b6fbf566dec1304d3345f9734044021e.
Status: implementação local e simulações; NÃO homologado para apagar dados reais.
Nenhuma branch será excluída. main, Neon, Render, APK/AAB e evidências históricas preservados.

## Limite desta entrega

O pedido autenticado existente retorna 202/Pending; não equivale a exclusão.
O novo AccountDeletionProcessor é separado da API normal e não está registrado no DI,
nem possui serviço agendado ou executável que o dispare. Somente testes usam efeitos
em memória. Há um adaptador de journal PostgreSQL preparado, desabilitado por padrão,
e uma porta de exclusão do provedor sem transporte HTTP real ou credenciais.
Não existe ainda adaptador real de apagamento financeiro/bloqueio de acesso:
a implementação e revisão desse componente devem obedecer à matriz abaixo.
Não existe ponte operacional automática do AuditEntries/Pending para o novo journal.
Nenhuma migration, consulta de banco, chamada ao provedor ou exclusão real foi executada.

## Inventário e matriz de tratamento

Fontes locais: AppDbContext.cs; FinanceConfigurations.cs; FoundationConfigurations.cs;
MonetizationConfiguration.cs; PlatformAuthorizationConfiguration.cs; migration IdentityFoundation;
AccountDeletionRequestStore.cs e entidades em Domain. Inspeção de fonte, não de dados reais.
Todas as ações abaixo são propostas condicionadas à política aprovada, autorização e testes.
Nenhum prazo de retenção foi definido; análise jurídica e aprovação do PO pendentes.

| Dados/entidades existentes | Propriedade/dependência | Tratamento proposto | Condição e retenção |
|---|---|---|---|
| Accounts, Categories | TenantId + UserId; referenciadas por operações | Excluir dados pessoais autorizados após dependentes | Não remover contas/categorias de terceiros; sem recomputar saldos de terceiros |
| Transactions, Transfers, LedgerEntries | Escopo composto; ledger imutável no fluxo normal | Expurgo de privacidade separado, incluindo filhos | Não usar estorno/CRUD financeiro para simular exclusão; revisão dedicada |
| CreditCards, CreditCardPurchases, CreditCardInvoices, CreditCardInstallments, CardMovements, CreditCardAdjustments | Escopo composto e FKs restritivas; cartão referencia conta preferida | Excluir filhos e depois pais do mesmo titular | Preservar faturas e pagamentos de terceiros; nenhuma cobrança externa nesta rotina |
| Budgets, Goals, ExpenseReductionGoals | Usuário/tenant; orçamento e redução referenciam categoria | Excluir itens do titular | Preservar registros de outros membros |
| PayYourselfFirstPlans, PayYourselfFirstPlanRevisions, EmergencyFundPlans | Revisões dependem do plano | Excluir revisões antes dos planos | Não executar transferências/aplicações |
| InvestmentAssets, InvestmentTransactions, TargetPortfolioAllocations | Ativo depende de conta; transações/alocações dependem do ativo | Excluir dependentes antes dos ativos | Sem ordens de investimento reais |
| FinancialNotifications | Usuário/tenant | Excluir conteúdo pessoal | Sem envio de novas notificações |
| SyncOperations, FinancialOutbox | Usuário/tenant; recibos/payloads podem conter dados | Excluir payloads/recibos aprovados e impedir reprocessamento | Bloquear novos comandos antes; validar eventos em trânsito |
| UserProfiles | TenantId + UserId | Excluir perfil do titular | Não afetar perfis de outros membros |
| UserSessions | UserId; hashes de credenciais | Invalidar todas e expurgar conforme política | A ausência da identidade no provedor não prova revogação de JWT já emitido |
| TenantMemberships | UserId + TenantId | Remover somente vínculo do solicitante | Após resolver responsabilidade; nunca apagar tenant compartilhado em cascata |
| Tenants.OwnerUserId | Responsável e recursos compartilhados | Bloquear enquanto houver responsabilidade não resolvida | Transferência ou encerramento controlado exige fluxo aprovado, não executado aqui |
| PlatformRoleAssignments | UserId, GrantedBy, RevokedBy, Reason | Bloquear último SuperAdmin; minimizar identificadores conforme política específica | Referências do solicitante em atos de outros usuários exigem revisão; não apagar histórico alheio |
| UserSubscriptions | UserId e identificador externo de compra | Excluir/anonimizar conforme política e obrigação aplicável | Exclusão de conta não equivale a cancelamento/reembolso; Billing permanece desabilitado |
| PaymentEvents | IDs/fingerprint externos; sem UserId no modelo atual | Preservar até vínculo e retenção serem comprovados | Não inferir titular nem apagar eventos por proximidade; bloqueio se impossibilitar conclusão segura |
| PlanDefinitions, PlanEntitlements | Catálogo global | Preservar integralmente | Não alterar planos/direitos de outros usuários |
| AuditEntries e pedido Pending existente | UserId, correlação e recibo de segurança | Minimização/anonimização controlada; manter só evidência necessária | Sem retenção indefinida presumida e sem remoção de logs de terceiros |
| Novo journal e restore_exclusions | ID de solicitação, política e fingerprint HMAC | Remover Subject ao concluir; preservar recibo mínimo e exclusão de restauração | Fingerprint é pseudônimo, ainda exige proteção, chave gerida e retenção aprovada |
| Identidade e sessões no provedor Auth | Subject verificado, ambiente exato | Excluir e confirmar ausência; invalidar sessões | Sem endpoint administrativo presumido; contrato/credencial escopada e revisão pendentes |
| Backups, exportações, logs, caches, dispositivos | Fora do banco principal | Política de expurgo e filtro de restauração antes de reabrir acesso | Não apagar backups nesta etapa; inventário operacional e integração pendentes |

A ordem de FKs é requisito do futuro adaptador, não um DELETE já validado. Primeiro
LedgerEntries/CardMovements/parcelas/transações de investimento/alocações/revisões;
depois compras, faturas, transações, transferências e entidades que referenciam
contas/categorias; pais por último. A sequência exata deve ser obtida do schema efetivo
e testada em transação isolada. DeleteBehavior.Restrict e o guard append-only do
AppDbContext impedem reaproveitar indiscriminadamente o caminho normal de SaveChanges.
Nunca usar DELETE de Tenants como atalho: há cascata em TenantMemberships.

## Processamento, segurança e recuperação

Pending -> AccessBlocked -> RestoreProtected -> DataErased -> IdentityDeleted -> SessionsInvalidated ->
Verified -> Completed. Status separados: Pending, RetryPending, Blocked, Completed.
O estado só avança após evidência do efeito com o mesmo RequestId/ambiente/Subject/política.
Completed exige confirmação de ausência de dados autorizados e identidade, sessões inválidas,
terceiros preservados e registro anti-restauração. Essas verificações são contratos
simulados nesta entrega, não provas de sistemas reais.

Antes do primeiro efeito: política aprovada, confirmação recente da identidade obtida
por canal confiável, nenhuma retenção impeditiva, nenhum tenant compartilhado sob sua
responsabilidade e nenhum último SuperAdmin protegido. Sem provedor configurado o
processador não bloqueia nem apaga a conta. A avaliação é repetida na retomada.
A confirmação recente não pode vir de um timestamp declarado livremente pelo cliente.

O futuro adaptador BlockAccess deve verificar as dependências novamente e bloquear
atomicamente novas sessões, mutações e mudanças de responsabilidade. Precisa ser respeitado
pela API e renovação de sessão; essa integração não foi alterada nesta ordem.
Cada efeito deverá validar o fencing token e gravar recibo idempotente junto da mutação.
O journal sozinho não impede um worker antigo de causar efeitos fora do banco.
Sem essas garantias, a execução real permanece BLOQUEADA.

OperationId é estável por solicitação/etapa. Perda de resposta ou de checkpoint permite
repetir o mesmo efeito idempotente. Lease com expiração, fence crescente e CAS por revisão
impedem checkpoint obsoleto; não são promessa de exactly-once para provedores externos.
Falhas tipadas geram RetryPending sem mensagem sensível. Verificações finais negativas
geram Blocked; cancelamento/interrupção não geram falso Completed. Uma eliminação já
realizada não é revertida recriando dados; retoma-se do último checkpoint seguro.

VerifiedAuthDeletionAdapter aceita Deleted/AlreadyAbsent somente depois de consulta
independente que confirme ausência da mesma identidade. Ambientes não suportados e
etapas incorretas não chamam o transporte. Nenhum URL de provedor foi inventado.
HMAC com chave externa de pelo menos 32 bytes e ambiente/Subject delimitados prepara
um identificador de restauração sem guardar e-mail/senha/token. Chave de produção e
pipeline de restauração não foram provisionados. A restauração real deverá consultar
o registro antes de reabrir acesso, inclusive ao restaurar backup anterior à exclusão.

## SQL preparado, não executado

infra/privacy/review/023_account_deletion_journal.sql é rascunho de schema, NÃO uma
migration EF registrada. Cria journal/restore_exclusions, ativa FORCE RLS e nega PUBLIC;
intencionalmente não cria roles, grants ou policies operacionais. O runtime atual não
ganha privilégios de exclusão. A nomenclatura 023 é proposta para revisão, não migration aplicada.
PostgresDeletionJournal exige destino/identidade explícitos e execução aprovada;
por padrão recusa abertura de conexão. Não aceita runtime, neondb_owner ou roles
administrativas existentes; verifica atributos/memberships e TLS remoto VerifyFull.
ACL/RLS efetivas, persistência, lease, falhas e concorrência PostgreSQL NÃO foram testadas.
Rollback não deve apagar journal/tombstones nem restaurar dados pessoais automaticamente.

## Evidências locais

Execução em 27/11/2026 no diretório oficial D:\Curso\APP\RassAppControleFin:

- dotnet build src/RassAppControleFin.Api/RassAppControleFin.Api.csproj -c Release --no-restore:
  êxito, 0 avisos, 0 erros. Não iniciou API ou banco.
- dotnet test tests/RassAppControleFin.UnitTests/RassAppControleFin.UnitTests.csproj -c Release
  --no-restore --filter "FullyQualifiedName~AccountDeletionProcessorTests|FullyQualifiedName~VerifiedAuthDeletionAdapterTests":
  execução inicial: 29 aprovados; após correção DevSecOps: 47 aprovados, 0 falhos, 0 ignorados.
- Casos: conclusão/reenvio, identidade recente, política, hold, último admin,
  responsabilidade compartilhada, ambiente/Subject divergente, provedor ausente,
  falha depois de excluir no fake, checkpoint perdido, concorrência, lease vencido,
  verificação negativa em cinco condições, ausência confirmada e integridade do checkpoint.
- A retomada usa snapshot JSON e nova instância em memória. NÃO prova durabilidade em disco.
- Os dados apagados nesses testes existem somente em listas sintéticas em memória;
  registros do outro usuário e seus valores são comparados antes/depois.

## Dependências para homologação futura

1. Aprovar política jurídica por categoria, condições de retenção e responsabilidades.
2. Revisar schema, papel mínimo, RLS/fence e adaptador real de efeitos/invalidação.
3. Aprovar contrato do provedor e transporte autenticado, sem privilégios excessivos.
4. Autorizar separadamente PostgreSQL isolado e testes de duas identidades, reenvio,
   concorrência, crash/rollback e reconstrução do journal; migrations seguem suspensas.
5. Validar restauração de backup, integrações externas, sessão/JWT e fluxo Android.
6. Completar contato/URLs e refletir somente comportamento efetivamente homologado.

Parecer: GO apenas para revisão do diff local. Exclusão efetiva real e conformidade
Google Play NÃO HOMOLOGADAS. FIN-03/FIN-04 e MVP permanecem NO-GO conforme decisões do PO.
## Correção DevSecOps autorizada — 27/11/2026

Escopo limitado ao modelo local, portas e simuladores. Sem commit e sem execução real.
SQL de revisão e PostgresDeletionJournal não foram alterados nesta correção.

### Ordem comprovada em memória

1. Assess: valida identidade recente, política, tenant compartilhado, último admin e impedimentos.
2. AccessBlocked: grava barreira de sessões/operações no armazenamento simulado.
3. RestoreProtected: grava registro antirrestauração e exige leitura independente confirmada.
4. Antes de cada efeito seguinte: verifica alvo, posse/lease, barreira e registro confirmado.
5. DataErased -> IdentityDeleted -> SessionsInvalidated -> Verified -> Completed.

O teste Restore_record_is_persisted_and_read_back_before_any_erasure comprova
`block -> restore.persist -> restore.confirm` antes de `erase -> provider.delete`.
Uma escrita retornando sucesso sem confirmação por leitura não permite apagamento.
Falha após a escrita e antes do checkpoint mantém a barreira e o registro; a retomada
com novas instâncias e snapshots JSON não duplica o efeito. Isso simula o contrato
de persistência, NÃO demonstra durabilidade física do registro.

DeletionInvocation passa LeaseId, Fence e Revision, além do alvo e OperationId.
Os efeitos simulados verificam posse e aplicam a mutação sob o mesmo lock do journal.
Os testes expiram a posse ENTRE o precheck e o efeito: dados, identidade e sessões
não são alterados pelo worker vencido; outro worker retoma sem repetir efeitos.
Há cobertura de worker antigo que volta depois de outro já ter concluído e de
cancelamento antes do primeiro efeito. Nenhum deles pode produzir falso Completed.

VerifiedAuthDeletionAdapter exige credenciais de fencing válidas e confirmação de
posse antes de RemoveAsync. A implementação padrão dessa confirmação nega execução.
A futura integração deve serializar/validar o despacho e seus recibos; checar antes
de uma chamada HTTP isoladamente não torna o provedor atômico com o journal.
Nenhum transporte real foi criado ou utilizado.

DeletionOperationGate prepara o ponto comum de bloqueio de sessão existente,
nova sessão, renovação, mutação financeira e mudança de responsabilidade.
Os cinco cenários recusam o solicitante durante processamento e preservam outros
usuários/ambientes. Falha na leitura da barreira propaga erro e não libera acesso.
A API atual não foi conectada ao gate: não há alegação de bloqueio efetivo em Production.

DeletionRestoreGate prepara a consulta ao registro ANTES de importar dados de um backup.
O teste usa backup sintético anterior à exclusão interrompida e preserva somente o
outro usuário. Se o registro estiver indisponível, a restauração não é autorizada.
O procedimento real deverá consultar uma versão ATUAL e íntegra do registro, independente
do backup que está sendo recuperado. Restaurar também uma cópia antiga do registro
não é suficiente. Backups, pipeline de recuperação e chaves não foram modificados.

Checkpoints agora exigem FormatVersion=2 para incluir RestoreProtected explicitamente;
formatos ausentes/desconhecidos são rejeitados, sem reinterpretar números de fases de
rascunhos antigos. Não houve conversão de dados ou migration.

### Resultado final verificável

- Suíte focada: 47 aprovados, 0 falhos, 0 ignorados (18 casos adicionais ao conjunto inicial).
- API Release: compilação com êxito, 0 avisos e 0 erros.
- git diff --check: sem erros de whitespace; documentos históricos preexistentes preservados.
- Uma chamada da ferramenta perdeu a resposta; confirmou-se ausência de testes em execução,
  sem encerrar processos, e obteve-se resultado terminal verificável. Não houve teste externo.

### Diff desta correção

- Application/Privacy/AccountDeletionProcessor.cs: etapa anterior ao apagamento e segurança por efeito.
- Application/Privacy/DeletionProcessingContracts.cs: etapa, tokens, evidências e interfaces de leitura.
- Application/Privacy/DeletionCheckpointCodec.cs: versão explícita do checkpoint.
- Application/Privacy/VerifiedAuthDeletionAdapter.cs: posse obrigatória antes do despacho.
- Application/Privacy/DeletionSafetyGates.cs: gates locais de operações e restauração.
- UnitTests/AccountDeletionProcessorTests.cs e VerifiedAuthDeletionAdapterTests.cs: simuladores e regressões.
- Esta matriz e docs/PROJETO_CONSOLIDADO.md: evidências e limites atualizados.

Parecer residual: ressalva de ORDEM tratada e testada no modelo local. Continua NO-GO
para execução real. Faltam adaptadores duráveis revisados, integração dos gates em todos
os pontos de entrada, despacho protegido no provedor, ACL/RLS e validação integrada,
política aprovada e procedimento operacional de backup/retomada. Nenhuma autorização
para essas operações decorre dos testes simulados. Nenhuma branch, backup, usuário ou
dado real foi excluído. FIN-03, FIN-04 e o estado do MVP não são alterados por esta entrega.
## Atualização verificável — 29/11/2026

Seis testes reais PostgreSQL18 local comprovam journal, concorrência, CAS/fencing,
rollback e antirrestauração durável. Cinquenta e cinco unitários focados passaram.
Um teste vermelho demonstrou salto indevido de fase no SaveAsync; o adaptador agora
carrega FOR UPDATE e valida a transição persistida antes do CAS/commit. TRX preservado.
PostgresDeletionControls lê/grava os registros sob posse do lease e transação.
O registro de acesso armazena HMAC, não Subject; chave Production/rotação não provisionadas.
IRestoreExclusionReader é durável. IDeletionAccessBarrier foi exercitado com o gate local,
mas NÃO está registrado nos endpoints/sessões. AccessBlockRecorded não significa
bloqueio efetivo de API, Auth ou mutações em trânsito.
SQL024 é revisão, não migration EF. Testes restritos a localhost/rass_sprint1_tests,
com roles temporárias sem SUPERUSER/BYPASSRLS/memberships e policies isoladas por ambiente.
Roles/policies de teste removidas ao final; checkpoints sintéticos preservados.
Nenhuma role de Production recebeu privilégios e nenhum apagamento/provedor real foi chamado.
Permanecem pendentes adaptadores operacionais, enforcement, destino Auth explícito,
credencial segura, retenção aprovada e restauração operacional. Nunca presumir ausência
na identidade consultando uma branch diferente do provedor correto.
Contrato: https://neon.com/docs/reference/api/auth/delete-branch-neon-auth-user.
Detalhes: ../homologacao/ENCAMINHAMENTOS_FIN04_20261129.md. Nenhum Completed real emitido.