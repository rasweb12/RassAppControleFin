# Organização Git — inventário para decisão do PO

27/11/2026. Nenhuma branch, tag, release, pasta ou worktree foi excluída.
Diretório oficial: D:\Curso\APP\RassAppControleFin.

## Estado preservado

- `main` local: `ba389d50b8481123cc7e0cdb10893c3a6dc16fb8`, intocada.
- `origin/main` e HEAD consultado no GitHub: `84eb29557b36f8798778bc0f233d8342180e5ecc`.
- O main local já estava quatro commits à frente do remoto: a08e62a, ed09faa,
  32c8e30 e ba389d50. Não foi feito reset, rebase, merge, push ou alinhamento.
- `validation` foi criada localmente a partir de ba389d50 e é a única branch de trabalho.
- Nenhuma branch validation remota foi criada; publicação remota não executada.
- Único worktree registrado: diretório oficial, agora associado a validation.
- Nenhuma tag local encontrada no inventário; nenhum comando de exclusão executado.

## Ancestralidade FIN-03

`git merge-base --is-ancestor 32c8e30 ba389d50` retornou 0.
ba389d50 contém 32c8e30, ed09faa e a correção final de Account.UpdateDetails.
É a referência integral para o APK de homologação FIN-03. Os novos commits de
investigação em validation não alteram esse código financeiro quando contêm só testes/docs.

## Branches e commits exclusivos

Contagem abaixo compara cada referência com a base ba389d50; nenhum commit exclusivo
necessário foi encontrado nas três branches antigas. O avanço local de sprint16 em
relação à própria origin é 02e43d4, já contido em ba389d50.

| Branch local/remota | SHA observado | Commits exclusivos fora da base | Worktree própria | Classificação |
|---|---|---:|---|---|
| main | ba389d50 | Base protegida | Não após a troca para validation | PRESERVAR |
| validation | Criada em ba389d50 | Novos testes/docs somente nesta branch | Diretório oficial | PRESERVAR |
| codex/checkpoint14-production-plan | 228804903e745de4cbc44f72175f07b2a282143e | 0 | Não | CANDIDATA À EXCLUSÃO, aguarda PO |
| origin/codex/checkpoint14-production-plan | 228804903e745de4cbc44f72175f07b2a282143e | 0 | Não | CANDIDATA À EXCLUSÃO, aguarda PO |
| codex/sprint16-monetization-admin | 02e43d4565f76c704cf3d409fc316ebb8d96791e | 0 | Não | CANDIDATA À EXCLUSÃO, aguarda PO |
| origin/codex/sprint16-monetization-admin | 9e06b55b59a9fccb9513610d23176eed1e55fbdf | 0 | Não | CANDIDATA À EXCLUSÃO, aguarda PO |
| codex/sprint20-functional-api-release | f8d565e5830ffeb10c2cc63c6cc860d3ea7d972e | 0 | Não | CANDIDATA À EXCLUSÃO, aguarda PO |
| origin/codex/sprint20-functional-api-release | f8d565e5830ffeb10c2cc63c6cc860d3ea7d972e | 0 | Não | CANDIDATA À EXCLUSÃO, aguarda PO |
| origin/main | 84eb29557b36f8798778bc0f233d8342180e5ecc | 0 | Referência remota protegida | PRESERVAR |

Os heads remotos foram consultados por `git ls-remote --heads origin`, sem fetch,
prune ou push. Antes de qualquer exclusão autorizada, reconferir o head e a ausência
de novos commits/worktrees. A meta de duas branches ainda não foi concluída:
existem cinco locais e quatro heads remotos; três nomes antigos permanecem retidos.

## Alterações e artefatos preservados

Fora do checkpoint de investigação: alterações preexistentes em EVIDENCIAS_TESTES.md,
MATRIZ_FUNCIONAL.md, RELATORIO_FINAL.md e o relatório ainda não rastreado
`docs/publicacao/PRONTIDAO_GOOGLE_PLAY.md`. Nenhum desses arquivos foi descartado.

| Item conhecido | Classificação nesta rodada |
|---|---|
| AAB ba389d50 e hashes/assinatura/logs em build/play-candidate-ba389d50 | PRESERVAR |
| APK diagnóstico E17 e pasta rass-e17-a08e62a-artifacts | PRESERVAR |
| Evidências rass-e17-physical-20261127 | PRESERVAR |
| Remanescentes rass-homolog-13fc68f-20261111 | PRESERVAR, sem recuperação/remoção nesta ordem |
| ZIP PostgreSQL 18.7-2 em build/fin03-isolated-20261127 | PRESERVAR; baixado pela equipe, não é cluster validado |
| Builds e temporários adicionais não inventariados em detalhe | Sem autorização de exclusão; não presumir obsolescência |

Não foi feita varredura destrutiva ou remoção de diretórios. Apenas um worktree Git
foi identificado. Neon, suas branches PostgreSQL, backups e dados são intocáveis;
Render também não foi alterado. A revisão integral de outros temporários fica
separada da proposta de excluir referências Git acima.
