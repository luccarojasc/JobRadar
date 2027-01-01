# JobRadar

[English](README.md) · [Backlog](BACKLOG.md) · [Alterações](CHANGELOG.md) · [Manual de utilização](docs/manual.md)

O JobRadar será um aplicativo para Windows que ajuda a encontrar vagas, comparar requisitos e acompanhar candidaturas. A pessoa candidata revisa o material e faz o envio no site da empresa.

**Estado do projeto — planejamento.** Este pacote reúne a documentação inicial e arquivos de configuração do repositório. A primeira distribuição do executável está prevista para a v1.0.0.

## Fluxo previsto

1. Reunir anúncios públicos e alertas, agrupando publicações duplicadas quando houver confirmação.
2. Comparar a compatibilidade técnica com a nota geral e conferir dados ausentes ou estimados.
3. Preparar um currículo de uma página no idioma da vaga e revisar cada candidatura.
4. Enviar no site original, confirmar o envio e acompanhar o processo no Kanban.

## Tecnologias e contribuições

A arquitetura proposta usa ASP.NET Core, EF Core, SQLite, React, TypeScript e WebView2. A interface será em português do Brasil, inicialmente para uso individual no Windows.

Mantenha dados pessoais, credenciais, exportações e mensagens reais fora do repositório. Use exemplos fictícios nos testes. Consulte as tarefas no backlog.
