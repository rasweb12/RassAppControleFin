# Encaminhamentos após aceite FIN-04 — 29/11/2026

FIN-04 9569a18 APROVADO COM RESSALVAS pelo PO nos nove cenários sintéticos.
Conciliação real e MVP NO-GO preservados. Não se repetiram os 479 testes nem os nove cenários.

## Dashboard Markdown

- Commit ecfd6c95881b7766464bc6be5960d2ebb2046841, exclusivo de três arquivos Flutter.
- _InsightCard reutiliza AssistantMarkdown; estilo branco e altura1,4 preservados.
- Sem mudanças no provedor, prompt, conteúdo financeiro ou cálculos. Links/HTML inertes.
- Cinco testes focados aprovados e flutter analyze concluído sem problemas.
- APK productionRelease1.0.0+1, pacote com.rassapp.rassapp_controlefin, APIHTTPS9569a18.
  SHA256:8537330FCC97607A736E5CBE7598902423062CD037B7DFB6A5B46203569E9A28.
  Certificado v2 RSA4096 preservado; URL local, keystore e .env ausentes na inspeção.
- Atualizado com install-r no emulador/celular, preservando dados e sessão, sem repetir E17.
- Resposta real autorizada no emulador: receitas3007, despesas568, listas e negrito corretos;
  rolagem conferida. PO confirmou também no celular. APK9569a18 e AABba389d50 preservados.
- Evidências: mobile/rassapp_controlefin/build/finalization-20261129, imagens
  dashboard-markdown-response.png e dashboard-markdown-scrolled.png, manifesto e hash.
- Uma captura incidental da tela Recentes foi preservada por revisão automática e não é
  usada como evidência. Não publicar capturas privadas ou de aplicativos alheios.

## Exclusão — persistência isolada, ainda sem apagamento

- Seis testes novos PostgreSQL18 local aprovados; 55 unitários focados aprovados.
- Defeito reproduzido: SaveAsync aceitava salto de fase. TRX vermelho preservado;
  correção valida checkpoint persistido com FOR UPDATE e CAS na mesma transação.
  Releitura após rejeição comprova rollback, Pending e revisão intactos.
- Confirmados: persistência entre conexões/reenvio, lease concorrente exclusivo, fencing
  após takeover, isolamento de ambientes, rejeição de identidade/fingerprint forjados,
  antirrestauração confirmada após commit, append-only e runtime sem DELETE no journal.
- Bloqueio usa HMAC ambiente/identidade; chave Production não gerada.
- PersistedDeletionSafety.AccessBlockRecorded significa registro durável, NÃO enforcement
  da API/provedor. Não está ligado a sessões, mutações ou apagamento reais.
- SQL024 é revisão/teste local, não migration EF. Nenhuma alteração desse schema no Neon.
- PENDENTES: ponte202→worker; enforcement de sessões/mutações/ownership; adaptador de
  apagamento e verificação de terceiros; destino Auth exato, credencial segura,
  política de retenção aprovada e procedimento operacional de restauração.
- Contrato oficial de remoção do provedor, não prova de integração operacional:
  https://neon.com/docs/reference/api/auth/delete-branch-neon-auth-user

## Nubank — somente leitura

- Titularidade conferida com identidade verificada informada pelo PO.
- Legado não representa os dois ciclos: novembro ausente, compras/parcelas divergentes,
  pagamento antigo ligado a dezembro e crédito histórico na razão. Nenhuma correção real.
- PO confirmou referência bancária3011,89 antes e0 depois do pagamento em27/11,
  já considerando novembro. Isso não autoriza novo débito histórico.
- Auditoria privada: build/finalization-20261129/nubank-reconciliation-review.md.
  Identificadores e detalhes financeiros privados não são versionados.
- Conciliação executável e autorização específica continuam pendentes.

## Limites

main/Render permanecem em9569a18; código novo somente em validation para revisão.
Sem novo deploy/migration Production, remoção real de identidade/dados ou Google Play.
As três documentações de outras sessões foram preservadas. MVP permanece NO-GO.
