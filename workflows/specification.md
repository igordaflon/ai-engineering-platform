# Workflow: Specification

**Objetivo:** transformar um card do Jira numa spec segura, esclarecida e revisada, que pessoas possam assinar. Só uma spec assinada e iniciada por um Tech Lead entra no [Software Feature Delivery](feature-delivery.md).

A esteira está em [SpecificationService.cs](../src/AIEngineeringPlatform.Agents/Specs/SpecificationService.cs), e as regras, no agregado [Specification.cs](../src/AIEngineeringPlatform.Core/Specifications/Specification.cs). O `SpecWorker` a executa em segundo plano, no processo do painel.

## Entrada

A cada `Automation:PollIntervalSeconds`, o `SpecWorker` busca os cards de `Automation:SpecRequestStatus` ("Gerar spec") dos projetos de `Automation:Repositories`. Para cada card:

- sem spec em andamento, cria uma, guarda o card como foi lido (título, descrição, critérios e um hash) e move o card para "Em especificação";
- com spec em andamento, não cria outra: só devolve o card para a coluna da spec.

O card é a intenção. Depois que a spec existe, o que vale é a spec.

## Etapas

```
Drafting ─┬─ com perguntas ─► AwaitingAnswers ─► Clarifying ─┬─ com perguntas ─► AwaitingAnswers
          └─ sem perguntas ─► QualityReview ◄───────────────┘

QualityReview ─┬─ passou ───────────► AwaitingApproval ─► Approved ─► InDevelopment
               ├─ barrou ───────────► Clarifying
               └─ barrou no limite ─► NeedsAttention

AwaitingApproval ou Approved ─ rejeição ─► Clarifying
Qualquer edição de pessoa ─────────────────► QualityReview
```

| Etapa | Quem | Recebe | Ferramentas | Produz |
|---|---|---|---|---|
| Rascunho | Agente **SpecWriter** | O card e o projeto (constitution e perfil) | Leitura do repositório | `SpecDraft`: documento, criticidade sugerida com justificativa e perguntas |
| Perguntas | PO ou Tech Lead, no painel | As perguntas do agente e as de pessoas | — | Respostas |
| Clarify | Agente **SpecClarifier** | A spec atual, as respostas, os apontamentos do quality e os motivos de rejeição | Leitura do repositório | Nova revisão e, se preciso, novas perguntas |
| Quality | Regras automáticas e o agente **SpecQuality** | A spec atual e o card | — | `QualityReport`: aprovada ou barrada, com os apontamentos |
| Assinaturas | Os papéis exigidos pela criticidade, no painel | A revisão atual | — | Assinaturas ou uma rejeição |
| Início | Um Tech Lead que assinou, no painel | A revisão aprovada | — | A spec entra na fila do desenvolvimento |

Os agentes da spec leem o repositório numa cópia própria, numa branch `spec/...`, sem escrever arquivos nem executar comandos. Cada chamada de agente é registrada como uma execução do workflow `Specification`, com entrada, saída, modelo e consumo, como as do desenvolvimento.

Um agente pode subir a criticidade, mas nunca baixá-la. Rebaixar é uma decisão de pessoa, que exige o papel mais alto que deixaria de assinar.

## Quality

O quality roda em duas camadas, e só a segunda usa modelo:

1. **Regras determinísticas** ([SpecQualityRules.cs](../src/AIEngineeringPlatform.Core/Specifications/SpecQualityRules.cs)), todas bloqueantes:
   - nenhuma pergunta aberta;
   - título, resumo, escopo, requisitos funcionais, critérios de aceite e justificativa da criticidade preenchidos;
   - IDs no padrão `RF-01`, `RNF-01`, `RN-01` e `CA-01`, sem repetição;
   - todo critério de aceite cita requisitos que existem, e todo requisito funcional é verificado por algum critério;
   - todo critério de aceite do card é coberto por um critério da spec;
   - nenhum marcador de texto pendente, como `TBD`, `TODO`, `a definir` ou `???`.
2. **Agente SpecQuality**, só se as regras passarem: ambiguidades, contradições, requisitos não verificáveis, riscos sem tratamento. Cada apontamento é bloqueante ou recomendação.

Se houver apontamento bloqueante, a spec volta ao clarify. Depois de `Approval:MaxQualityRounds` rodadas barradas seguidas, ela para em **Precisa de atenção**: uma pessoa edita a spec, faz uma pergunta ou pede ao agente uma nova tentativa, com as rodadas zeradas.

## Revisões e assinaturas

Cada mudança de conteúdo cria uma **revisão** imutável, com autor, motivo e o hash SHA-256 do conteúdo. Uma assinatura vale para uma revisão:

- editar a spec cria uma revisão nova, invalida todas as assinaturas e devolve a spec ao quality, que volta a ter todas as rodadas;
- uma rejeição invalida todas as assinaturas e devolve a spec ao clarify, com o motivo;
- mudar a criticidade não muda o conteúdo: as assinaturas continuam valendo, mas a spec pode passar a exigir um papel a mais.

Quando todos os papéis exigidos assinam a revisão atual, a spec fica **Aprovada**, e o hash dela é gravado como o hash aprovado.

## Início

**Iniciar** só funciona para um Tech Lead que assinou a revisão aprovada, com login recente. A plataforma confere que a revisão atual é a aprovada e que o conteúdo gravado ainda corresponde ao hash assinado. A spec vai para **Em desenvolvimento**, e o `DevelopmentWorker` a pega da fila do banco.

O desenvolvimento recebe a revisão assinada, e não o card: mudanças no card depois disso não entram.

## Falhas

| Situação | O que acontece |
|---|---|
| Um agente da spec falha | A spec fica em **Falha do agente**, com a etapa e o erro. PO ou Tech Lead podem tentar a etapa de novo |
| Uma pessoa altera a spec enquanto um agente trabalha nela | O resultado do agente é descartado. A esteira segue do estado em que a pessoa deixou a spec |
| O card não pode mudar de coluna | A spec segue. O aviso fica no log, e o card precisa ser movido à mão |
| A plataforma é encerrada durante uma etapa | A spec continua na etapa e é retomada na próxima execução |

## Rastreabilidade

Toda ação, de pessoa ou de agente, gera um evento de auditoria numerado, com quem, quando, a revisão e os detalhes. O banco recusa alterar ou apagar eventos, revisões e assinaturas: uma assinatura só pode ser marcada como invalidada, com o motivo. O painel mostra tudo na aba **Auditoria**.
