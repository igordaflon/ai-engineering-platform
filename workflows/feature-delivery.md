# Workflow: Software Feature Delivery

**Objetivo:** transformar uma demanda em código implementado, testado e revisado numa branch do repositório alvo, pronto para a revisão humana.

Este documento descreve o workflow. A execução está em [SoftwareFeatureDeliveryWorkflow.cs](../src/AIEngineeringPlatform.Agents/Workflows/SoftwareFeatureDeliveryWorkflow.cs), com o Microsoft Agent Framework.

## Com repositório (`--repo`)

A plataforma clona o repositório numa pasta própria e cria a branch `squad/<resumo>-<id>`. O repositório de origem nunca é alterado diretamente.

| Ordem | Etapa | Recebe, além da demanda e do projeto | Ferramentas | Produz |
|---|---|---|---|---|
| 1 | Requirements Agent | — | — | `RequirementsResult` |
| 2 | Architecture Agent | Requisitos | Leitura | `ArchitectureResult` |
| 3 | Developer Agent | Requisitos e arquitetura | Leitura, escrita e comandos | `ImplementationResult`, com os arquivos alterados |
| 4 | QA Agent | Requisitos, arquitetura e implementação | Leitura, escrita e comandos | `QaResult`, com os testes escritos e executados |
| 5 | Verificação | — | Plataforma, sem modelo | `VerificationResult`: build, testes e arquivos alterados |
| 6 | Code Reviewer Agent | Tudo o que veio antes | Leitura e diff | `CodeReviewResult` |

Se a revisão der `ChangesRequired`, há uma rodada de correção:

| Ordem | Etapa | O que faz |
|---|---|---|
| 7 | Developer Agent: correção | Trata os achados High e Critical, e os Medium simples |
| 8 | Verificação final | Build e testes de novo |
| 9 | Code Reviewer Agent: revisão final | Confere cada achado no código. O parecer dela é o final |

Há no máximo uma rodada de correção. Depois dela, o parecer vai para a revisão humana, seja qual for.

Ao final, se houver alterações, a plataforma faz um commit na branch, com o autor configurado em `Squad:GitAuthorName`. A cópia de trabalho é mantida para inspeção.

## Pull request e card (`--pr` ou `--jira`)

Com `--jira <card>`, a demanda é o título e a descrição do card, e os critérios de aceite da descrição entram no contexto como `acceptanceCriteria`. Os agentes os tratam como parte da demanda: os requisitos cobrem cada critério, o QA valida cada um, e o revisor aponta como achado High ou Critical o que não for atendido.

Antes da etapa 1, a plataforma confere o acesso ao GitHub e se o card pode ir para o status de validação. Depois do commit, há mais uma etapa:

| Etapa | Ferramentas | O que faz |
|---|---|---|
| Publicação | Plataforma, sem modelo | Envia a branch, abre o PR (rascunho se o parecer final for "Requer ajustes"), move o card para "Aguardando validação" e comenta o link do PR e o consumo da execução (custo estimado, tokens e consumo por etapa) |

Sem alterações, não há commit, e a publicação não acontece.

## Disparo pelo quadro (`serve`)

Com o comando `serve`, o workflow é disparado pela coluna "Pronto para IA", e não pela linha de comando. O card vai para "Em desenvolvimento" antes da etapa 1, e a execução é a mesma do `--jira`. Se ela falhar ou terminar sem alterações, o card vai para "Falha na IA", com o erro e a etapa. Os detalhes estão em [Automação pelo quadro do Jira](../README.md#automação-pelo-quadro-do-jira).

## Sem repositório

As etapas 1 a 4 e 6 rodam sem ferramentas: o Developer apenas propõe a implementação, e o QA define cenários sem executá-los. Não há verificação, correção nem commit.

## Contexto compartilhado

`FeatureDeliveryContext` começa com a demanda e recebe um resultado por etapa. Ele é enviado em JSON a cada agente e gravado como entrada da etapa.

Quando a execução informa um repositório alvo, o contexto traz também `project`, com a constitution do repositório, o perfil de stack e os comandos permitidos (`build`, `test`, `lint`, `format`). Todos os agentes recebem esse conteúdo e o seguem, com precedência da constitution sobre o perfil.

Os requisitos recebem IDs, como RF-01, RNF-01 e RN-01. As etapas seguintes citam esses IDs, o que permite rastrear um requisito até o componente, o passo de implementação e o cenário de validação.

## Ferramentas dos agentes

| Ferramenta | Quem usa | Limites |
|---|---|---|
| `list_files`, `read_file`, `search_files` | Architecture, Developer, QA, Code Reviewer | Só dentro da cópia de trabalho, nunca em `.git` |
| `write_file`, `edit_file`, `delete_file` | Developer, QA | Também nunca em `.squad`: a squad não altera as regras do projeto |
| `run_command` | Developer, QA | Só os comandos declarados no perfil ou na constitution, escolhidos pelo nome. O agente nunca escreve a linha de comando |
| `get_diff` | Code Reviewer | Diff de todas as alterações, incluindo arquivos novos |

## Conclusão

| Status | Quando ocorre |
|---|---|
| Concluída | A revisão (final, quando houve correção) foi produzida |
| Falhou | Uma etapa gerou erro ou respondeu fora do contrato. As etapas seguintes não são executadas, e não há commit. Também ocorre quando o pré-voo ou a publicação falham; nesse caso, o commit já feito continua na cópia de trabalho |
| Cancelada | O usuário interrompeu a execução |

O parecer da revisão não altera o status: uma execução concluída pode ter o parecer "Requer ajustes". Build ou testes falhando na verificação também não encerram o workflow: viram um achado Critical na revisão.
