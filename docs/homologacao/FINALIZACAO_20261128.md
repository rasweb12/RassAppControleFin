# Finalização autorizada — 28/11/2026

A autorização atual do PO revoga as suspensões operacionais anteriores dentro do escopo
de finalização. Permanecem proibidas exclusões de branches Neon e quaisquer operações
na Play Console. Preservar dados, backups, histórico e aprovações E14–E17.

## Checkpoint e integridade

- Branch de trabalho validation; checkpoint de privacidade 7177f5fec4350b90db751dc5f6957ab1780f9486.
- Os três documentos históricos com mudanças preexistentes permanecem fora desses commits.
- PostgreSQL portátil 18.7 local em 127.0.0.1:55432; banco exclusivo rass_sprint1_tests.
- ZIP verificado: SHA256 74F3740A2E7844118857F297C2067D226F8F2B0652DE96022CE54BB27CD60A79.
- Credenciais aleatórias somente no processo e arquivo local DPAPI ignorado pelo Git.

## FIN-03 — execução real PostgreSQL

1. Migrations 1–21 aplicadas somente no cluster local; roles técnicas sem privilégios elevados.
2. Fixture de controle: saldo 100,00 e versão 1, preservados após 21→22.
3. Backup local baseline-m21.dump: CACF944455A8122EEBD985AB59640A7B5C20F4F610F29187363EA06F3276142B.
4. Backup efetivamente restaurado em fin03_m21_restore: 21 migrations e fixture preservadas.
5. Migration 22 aplicada localmente e conferida. Runtime sem SUPERUSER/BYPASSRLS/CREATEDB/CREATEROLE/INHERIT;
   concessão temporária SET removida. 32 tabelas com FORCE RLS; a tabela de histórico EF é a exceção técnica.
6. Rollback testado somente na cópia restaurada com déficit sintético de -25,00: recusado pela
   constraint antiga, mantendo migration 22, saldo e versão. O guard de leitura não detectou a linha
   sob o escopo RLS do owner local; a validação da constraint abortou a transação. Não declarar que
   a mensagem customizada de reconciliação foi executada. Reconciliação/forward fix é necessária
   antes de qualquer rollback com déficits, sem normalizar saldos ou elevar limites automaticamente.
7. Regressão de banco: 100 aprovados, zero falhos/ignorados, excluindo explicitamente Category=LiveAuth.
   O filtro usa o mesmo limite de CI para não depender de um provedor ausente em localhost.

TRX: mobile/rassapp_controlefin/build/fin03-isolated-20261127/results/postgres-isolated-100.trx.
Inclui 12 novos casos financeiros: Pending sem débito, previsão consolidada negativa, Bank/Wallet
com saldo positivo/zero/negativo, edição cadastral, transições de status, estorno/cancelamento,
idempotência, versão antiga, restrições Investment/transferência, isolamento e pagamento parcial/rollback.
O teste de projeção confere as entradas persistidas e valor esperado; não substitui teste Android offline.

Primeiras execuções foram preservadas: dois erros da preparação de saldo inicial negativo foram
corrigidos criando déficit por despesa real; um teste de paginação passou a consumir todos os
cursores; o teste de contexto IA passou a usar identidade exclusivamente local e própria para
não acumular totais de outra execução. Nenhum assert financeiro/isolamento foi removido.
Um LiveAuth foi incluído indevidamente no primeiro filtro e recebeu 503 do destino localhost;
não tocou o login E17 de Production. LiveAuth não foi aprovado nem repetido nesta validação.

## Production — migration 22

- Preflight: neondb_owner/neondb, 21 migrations e constraint antiga confirmados.
- Snapshot anterior: snap-muddy-wind-b6kzjsw4, recovery-pre-fin03-m22-20261128,
  criado 2026-11-28T03:32:14Z; branch br-lucky-paper-b6egkr8q; full_size 36.274.176 bytes.
- SQL EF 21→22: SHA256 80D31961806DD6651991CCA12A9D9896D72A82AEE1CB65A0AD4E39C9EDD435B2.
- Aplicação transacional via conector: troca somente CK_Accounts_Balance e registro EF 10.0.13.
- Lock limitado a 10 segundos; pré-condição exata do histórico; digest de todas as contas antes/depois.
- Resultado: 22 migrations; 14 contas preservadas; digest inalterado; RLS/FORCE RLS mantidos.
- Nenhuma compra, fatura, pagamento, saldo, conta ou transação financeira foi alterada.

FIN-03 servidor/schema tem validação de banco. Android offline/reinício e aceite final continuam pendentes.

## FIN-04 — evidência persistida, sem reparo automático

Somente leitura em Production: cartão Nubank e fatura dezembro/2026, 3.014,57 em aberto,
TotalAmount armazenado 5.614,57 e PaidAmount 2.600,00; Outstanding do cartão 2.600,00.
Compras somam 5.614,57; parcelas e movimentos de compra somam 5.200,00; pagamento registrado 2.600,00.
A divergência explica a rejeição atual por card.TryPay quando o pedido é 3.011,89, mas não
prova por si só a origem histórica ou qual registro deve ser corrigido.

O PO informou que 3.014,57 é o TOTAL ORIGINAL da fatura e que 5.614,57 refere-se a outra conta.
Essa confirmação impede adotar o total persistido como verdade comercial. É necessário reconciliar
identificadores/compras/pagamentos com a conta/identidade efetivamente utilizada, preservando histórico.
Se os 2.600,00 já pagos pertencerem à mesma fatura original de 3.014,57, faltariam 414,57; não executar
pagamento de 3.011,89 nem ajustar dívidas assumindo a resposta. Nenhum reparo financeiro foi realizado.

O teste PostgreSQL reproduz tanto pagamento parcial válido quanto dívida inconsistente, confirmando
rollback persistido de saldo, versão da fatura e ledger na rejeição. FIN-04 continua aberto para reconciliação.

## IA, privacidade e Android

- Contexto IA isolado e consistente com Dashboard aprovado na regressão PostgreSQL.
- Resposta real Android histórica preservada; nova correlação autenticada/Gemini permanece pendente.
- Contato público confirmado: rasscontrolefinanceiro@gmail.com.
- Páginas /privacy e /account-deletion preparadas na API existente por recursos HTML embarcados.
  Canal externo mailto e protocolo Pending descritos sem promessa de exclusão concluída.
- 22 testes HTTP de páginas legais/API/fronteira anônima aprovados. TRX api-legal-pages.trx.
- Não foi encontrada credencial de gerenciamento Neon nas configurações locais; o PO não sabe
  indicar uma. O conector não entrega automaticamente suas credenciais ao runtime.
- Processador de exclusão permanece preparado, separado e não operacional; não houve apagamento real.
- ADB detectou somente emulator-5554; nenhum celular físico disponível nesta verificação.
- Controle de janela Windows falhou com helper os error 267; não é falha comprovada do aplicativo.
- Nenhum novo APK foi gerado/instalado nesta etapa. Artefatos anteriores preservados.

## Encerramento desta evidência

Não tratar testes de handlers/PostgreSQL como homologação Android. Não declarar exclusão funcional
ou conformidade Google Play. Deploy e APK finais deverão registrar SHA efetivamente implantado.
MVP NO-GO até reconciliação FIN-04, exclusão efetiva e validações integradas restantes.