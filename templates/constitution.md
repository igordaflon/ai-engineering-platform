---
# Perfil de stack da plataforma (pasta profiles/). Sem esta linha, a stack é deduzida pelos arquivos do repositório.
stack: dotnet
# Opcional: substitui os comandos do perfil.
# build: dotnet build src/MeuServico.sln
# test: dotnet test src/MeuServico.sln --filter Category!=Integration
---

# Constitution: <nome do projeto>

Copie este arquivo para `.squad/constitution.md` no repositório e preencha cada seção. A squad
agêntica lê este arquivo em todas as etapas. Ele tem precedência sobre o perfil de stack da
plataforma.

Seja específico e curto. Uma regra que um revisor não consegue verificar não ajuda o agente.

## Sobre o projeto

O que o sistema faz, para quem e qual o domínio de negócio. Glossário dos termos do domínio.

## Arquitetura

- Estilo (camadas, hexagonal, vertical slices...) e onde fica cada tipo de código.
- Projetos ou módulos e a responsabilidade de cada um.
- Dependências permitidas entre eles.

## Convenções

- Padrões de nomes, pastas e organização que diferem do perfil de stack.
- Tratamento de erros, logs e validação.
- Bibliotecas padrão do projeto (mapeamento, validação, acesso a dados...).

## Testes

- Framework, onde ficam os testes e o que precisa de teste.
- O que é proibido em teste (rede, banco real, horário do sistema...).

## Proibido

- Coisas que a squad nunca deve fazer. Exemplos: alterar migrations já aplicadas, mudar contratos
  públicos sem versionamento, adicionar pacotes sem aprovação, tocar na pasta `legacy/`.

## Definição de pronto

- O que precisa ser verdade para um PR ser aberto. Exemplo: compila, testes passam, README
  atualizado quando há nova configuração.
