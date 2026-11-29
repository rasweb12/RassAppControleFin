# Admin.Web — autorização local — 29/11/2026

## Defeito confirmado e correção

Home e Platform tinham somente Authorize (autenticação), com filtragem visual ou
redirecionamento posterior. Agora usam políticas de autorização no servidor:
Admin.TenantOrPlatform e Admin.PlatformOnly. A negativa do cookie retorna HTTP403,
sem redirecionar um usuário autenticado para o login.

O resolver consulta a API em cada autorização, sem confiar em claims de perfil locais.
SuperAdmin é reconhecido pela resposta autorizada do dashboard global. TenantAdmin
é reconhecido pelos vínculos retornados pela API. A interface reutiliza esse resolver.
A autorização de cada operação e o isolamento financeiro continuam a cargo da API.
Isso não implementa telas de gestão de membros nem corrige políticas de membership.

ApiGateway ganhou um caminho explícito pelo principal autenticado para o middleware,
onde ainda não existe circuito Blazor. Reutiliza o ticket protegido, X-App-Session e
renovação existente, sem introduzir token de administrador no navegador.

## Evidências locais

19 testes focados aprovados, zero falhas/ignorados:
- 4 testes preexistentes de níveis e proteção visual;
- 9 novos de políticas, identidade anônima, claims forjadas e revogação;
- 3 testes HTTP reais em Kestrel efêmero com cookie sintético: User403/403,
  TenantAdmin200/403, SuperAdmin200/200 para área administrativa/global;
- 3 testes do gateway: ticket válido, renovação persistida e identidade sem ticket.

TRX local: mobile/rassapp_controlefin/build/finalization-20261129/results/admin-access-20261129.trx.
Build Release de Admin.Web e dependências concluído durante o teste.
Não são testes autenticados contra Production nem homologação visual do painel.

## Concessão solicitada pelo PO

Identidade imutável e e-mail verificado conferidos em leitura no provedor.
Nenhuma concessão executada. A conexão disponível neondb_owner não pode executar
platform_roles ou platform_grant_superadmin; a role administrativa isolada exige
uma credencial não disponível ao conector/localmente. A URI retornada pelo conector
para essa role não contém senha. Não houve rotação nem criação de credenciais.
A contagem obtida pela conexão owner é sujeita a RLS e NÃO comprova ausência de
SuperAdmins. Verificar atribuições pelo canal administrativo antes de bootstrap.

Dependência: disponibilizar a conexão administrativa isolada no mecanismo seguro de
execução; usar operação única, idempotente, auditada, com identidade já verificada.
Não conceder privilégios de banco ou papel administrativo do provedor à identidade.

## Outras frentes e limites

A proposta privada Nubank recebeu quadro antes/depois por ciclo, pagamentos e banco.
Divergências da razão impedem um patch corretivo definitivo; nenhuma escrita real.
A exclusão operacional não foi integrada nesta rodada: faltam transporte autenticado
configurado, enforcement operacional e homologação sintética completa; testes locais
anteriores não demonstram exclusão efetiva. Não declarar Completed/conformidade Play.

main, Render, schema, dados reais, APK/AAB e captura incidental preservados.
Incremento separado em validation, sem integrar privacidade não homologada à main.
MVP NO-GO.
