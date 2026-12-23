# Workflow: Software Feature Delivery

**Objetivo:** transformar uma spec assinada em código implementado, testado e revisado numa branch do repositório alvo, com um pull request pronto para a revisão humana.

Este documento descreve o workflow. A execução está em [SoftwareFeatureDeliveryWorkflow.cs](../src/AIEngineeringPlatform.Agents/Workflows/SoftwareFeatureDeliveryWorkflow.cs), com o Microsoft Agent Framework.

## Disparo

O workflow tem duas entradas, e só uma delas é real:

| Entrada | Quem dispara | O que a squad recebe | Saída |
|---|---|---|---|
| **Spec iniciada** | Um Tech Lead que assinou, com **Iniciar** no painel. O `DevelopmentWorker` pega a spec da fila do banco | A revisão assinada da spec, e não o card | Commit, push, PR e card em validação |
| **Simulação** | `new` na CLI, só com o DemoProvider | O texto da demanda | No máximo um commit numa cópia local |

Nenhuma coluna do Jira dispara o desenvolvimento. Antes da primeira etapa, a plataforma confere de novo que a spec está em desenvolvimento, que a revisão é a aprovada e que o conteúdo corresponde ao hash assinado. A esteira que leva o card até aqui está em [specification.md](specification.md).

## Etapas

A plataforma clona o repositório numa pasta própria e cria a branch `squad/<card>-<resumo>-<id>`. O repositório de origem nunca é alterado diretamente.

| Ordem | Etapa | Recebe, além da spec e do projeto | Ferramentas | Produz |
|---|---|---|---|---|
| 1 | **Spec aprovada** (plataforma, sem modelo) | — | — | `RequirementsResult` montado a partir da spec: requisitos, regras e critérios de aceite com os mesmos IDs |
| 2 | Architecture Agent | Requisitos | Leitura | `ArchitectureResult` |
| 3 | Developer Agent | Requisitos e arquitetura | Leitura, escrita e comandos | `ImplementationResult`, com os arquivos alterados |
| 4 | QA Agent | Requisitos, arquitetura e implementação | Leitura, escrita e comandos | `QaResult`, com os testes escritos e executados |
| 5 | Verificação (plataforma, sem modelo) | — | — | `VerificationResult`: build, testes e arquivos alterados |
| 6 | Code Reviewer Agent | Tudo o que veio antes | Leitura e diff | `CodeReviewResult` |

Na simulação pela CLI, a etapa 1 é o **Requirements Agent**, que escreve os requisitos a partir da demanda. Com uma spec, nenhum agente reescreve os requisitos: o que foi assinado é o que a squad recebe.

Se a revisão der `ChangesRequired`, há uma rodada de correção:

| Ordem | Etapa | O que faz |
|---|---|---|
| 7 | Developer Agent: correção | Trata os achados High e Critical, e os Medium simples |
| 8 | Verificação final | Build e testes de novo |
| 9 | Code Reviewer Agent: revisão final | Confere cada achado no código. O parecer dela é o final |

Há no máximo uma rodada de correção. Depois dela, o parecer vai para a revisão humana, seja qual for.

## Commit e pull request

Se a squad alterou arquivos, a plataforma grava a spec aprovada em `specs/<card>.md`, com o hash, as perguntas respondidas e a tabela de assinaturas, e faz um commit na branch com o autor de `Squad:GitAuthorName`. Depois, a etapa **Publicação** (plataforma, sem modelo):

1. envia a branch para o GitHub;
2. abre o PR contra a branch de origem, como rascunho se o parecer final for "Requer ajustes". A descrição traz a spec aprovada e as assinaturas, os critérios de aceite em caixas de seleção, os arquivos, os testes, a verificação e os achados da revisão;
3. move o card para `Jira:ReviewStatus` ("Aguardando validação") e comenta o link do PR e o consumo da execução: custo estimado, tokens, modelo, duração e consumo por etapa.

Antes da etapa 1, a plataforma confere o token do GitHub, o acesso ao repositório e se o card pode ir para o status de validação. Um erro de configuração aparece em segundos, sem gastar a execução.

## Contexto compartilhado

`FeatureDeliveryContext` começa com a demanda e recebe um resultado por etapa. Ele é enviado em JSON a cada agente e gravado como entrada da etapa.

Com uma spec, o contexto traz `approvedSpec`, o documento assinado inteiro, e os critérios de aceite dela em `acceptanceCriteria`. As instruções dizem a cada agente que a spec é a fonte da verdade, acima do texto original: nada de ampliar ou reduzir o escopo, e os IDs vêm dela. Se a spec estiver errada num ponto, o agente não a corrige por conta própria: registra o desvio, e na revisão um desvio da spec é um achado High.

Com repositório, o contexto traz também `project`, com a constitution do repositório, o perfil de stack e os comandos permitidos (`build`, `test`, `lint`, `format`), com precedência da constitution sobre o perfil.

Os IDs da spec (RF-01, RNF-01, RN-01, CA-01) passam por todas as etapas, o que permite rastrear um requisito até o componente, o passo de implementação, o teste e o achado da revisão.

## Ferramentas dos agentes

| Ferramenta | Quem usa | Limites |
|---|---|---|
| `list_files`, `read_file`, `search_files` | Architecture, Developer, QA, Code Reviewer | Só dentro da cópia de trabalho, nunca em `.git` |
| `write_file`, `edit_file`, `delete_file` | Developer, QA | Também nunca em `.squad`: a squad não altera as regras do projeto |
| `run_command` | Developer, QA | Só os comandos declarados no perfil ou na constitution, escolhidos pelo nome. O agente nunca escreve a linha de comando |
| `get_diff` | Code Reviewer | Diff de todas as alterações, incluindo arquivos novos |

## Conclusão

| Desfecho | Execução | Card | Spec |
|---|---|---|---|
| PR aberto | Concluída | "Aguardando validação", com o PR | Continua em desenvolvimento, ligada à execução |
| Concluída sem alterações | Concluída | "Falha na IA", com o consumo | Um Tech Lead que assinou pode tentar de novo |
| Uma etapa falhou ou respondeu fora do contrato | Falhou | "Falha na IA", com a etapa, o erro e o consumo | Um Tech Lead que assinou pode tentar de novo |
| A plataforma foi encerrada no meio | Cancelada | "Falha na IA" | Um Tech Lead que assinou pode tentar de novo |

A nova tentativa usa a mesma revisão assinada e confere o hash outra vez. Ela não volta a pedir assinaturas: para mudar o que será desenvolvido, é preciso uma spec nova.

O parecer da revisão não altera o status: uma execução concluída pode ter o parecer "Requer ajustes". Build ou testes falhando na verificação também não encerram o workflow: viram um achado Critical na revisão.
