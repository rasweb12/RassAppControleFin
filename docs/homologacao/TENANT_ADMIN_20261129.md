# TenantAdmin — simplificação autorizada — 29/11/2026

SuperAdmin e conciliação Nubank não são requisitos/bloqueios do MVP por decisão do PO.
Não houve nova concessão de perfis, cadastro, senha de usuário ou alteração de RLS.
Vínculo TenantAdmin ativo do usuário autorizado confirmado por leitura escopada.
A entrada no painel consulta vínculos existentes antes da plataforma global; TenantAdmin
não precisa da conexão administrativa isolada. User segue403, plataforma global protegida.
Autenticação compartilhada continua em /api/v1/auth/sign-in, com tickets protegidos no servidor.

## Correções e evidências

21 testes focados aprovados,0 falhas/ignorados; TRX privado:
mobile/rassapp_controlefin/build/finalization-20261129/results/tenant-admin-auth-timeout-final.trx.
A autenticação web original encerrou a tentativa manual em10s. Causa remota não determinada.
Timeout do cliente ajustado para30s por tentativa/35s totais, sem retry de POST.
Login distingue indisponibilidade de credenciais recusadas. A API não foi alterada.

Host local Release em http://127.0.0.1:5082/login, API HTTPS existente, sem novo serviço
externo. GET/login200 com formulário de autenticação e sem formulário de cadastro.
Primeira tentativa do PO falhou; segunda solicitada após correção, aguardando resultado.
Não declarar login ou homologação integrada aprovados com base apenas nos testes.

## Preservação e pendências

main/Render sem alteração nesta etapa. Credencial administrativa isolada criptografada,
sem uso necessário para acesso TenantAdmin; nenhuma concessão SuperAdmin executada.
Exclusão operacional continua pendente; a chave de gerenciamento do provedor não foi
localizada no armazenamento local. Geração de artefatos finais depende dos gates efetivos.
Documentos preexistentes e evidências privadas preservados. Nenhuma escrita no Nubank,
exclusão de branch Neon ou operação Google Play. MVP NO-GO até as validações restantes.

## Validação real confirmada pelo PO

Após a atualização local, o PO informou: "Abriu Status do sistema".
Login no Admin.Web local usando as mesmas credenciais existentes do aplicativo,
API Production existente e vínculo TenantAdmin ativo previamente conferido.
Não houve cadastro, concessão de perfil, SuperAdmin, mudança de senha pessoal ou RLS.
Nenhuma connection string administrativa foi configurada no processo Admin.Web.
Aceite limitado a login e abertura do painel nesse ambiente; não equivale a publicação
remota do Admin.Web nem a homologação de exclusão ou todos os gates do MVP.
A primeira tentativa terminou no timeout10s; sucesso posterior não determina a causa
remota histórica. Confirmados21 testes locais e o resultado manual real do reteste.
