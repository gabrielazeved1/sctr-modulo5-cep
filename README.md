# Módulo 5: Complex Event Processing (CEP) para causas raízes

Trabalho da disciplina **Sistemas Computacionais em Tempo Real**
Graduação em Engenharia de Computação, Faculdade de Engenharia Elétrica (FEELT), Universidade Federal de Uberlândia

| | |
|---|---|
| **Aluno** | Gabriel Azevedo Santos Lopes |
| **Professor** | Alan Petrônio Pinheiro |
| **Apresentação** | 08/12/2026, primeiro grupo da turma a apresentar |
| **Tecnologia** | C# (.NET 10), interface com Avalonia 12, testes com xUnit |

O Módulo 5 faz parte do sistema supervisório para o setor elétrico desenvolvido pela turma. Ele recebe os pacotes das casas da cidade, reconhece as quedas de energia concentradas numa área e avisa o Módulo 3 (mapa supervisório) com **um único alarme por evento**, contendo todas as casas afetadas. Quando a energia volta, o módulo encerra o alarme.

Este repositório tem o código final e as quatro versões do documento do projeto (TR-05).

---

## Sumário

1. [Documentos do projeto](#1-documentos-do-projeto)
2. [Visão geral da solução](#2-visão-geral-da-solução)
3. [Regras CEP](#3-regras-cep)
4. [Threads e máquinas de estados](#4-threads-e-máquinas-de-estados)
5. [Comunicação](#5-comunicação)
6. [Estrutura do repositório](#6-estrutura-do-repositório)
7. [Como executar](#7-como-executar)
8. [O que foi testado](#8-o-que-foi-testado)
9. [Telas](#9-telas)

---

## 1. Documentos do projeto

O documento segue o modelo de reporte técnico da disciplina (TR-01), baseado na IEEE Std 830-1998. Cada versão registra uma etapa do projeto.

| Versão | Data | Conteúdo | Arquivo |
|:---:|:---:|---|---|
| 1.0 | 24/10/2026 | Requisitos e validação, máquinas de estados, arquitetura de threads, pacotes e fluxo de mensagens | [TR-05 v1.0](documentos/TR-05_Modulo5_CEP_v1.0.pdf) |
| 1.1 | 27/10/2026 | Agrupamento por DBSCAN, formato das mensagens combinado com o Módulo 3 (sessão, partes de até 1.200 bytes) | [TR-05 v1.1](documentos/TR-05_Modulo5_CEP_v1.1.pdf) |
| 1.2 | 30/10/2026 | Orientações do professor: 300 mil casas a cada 10 s, meta de 100 ms para o alarme, estado periódico, contagem de perdidos, protótipo das telas | [TR-05 v1.2](documentos/TR-05_Modulo5_CEP_v1.2.pdf) |
| **1.3** | **08/12/2026** | **Implementação final:** regras CEP, DBSCAN, threads, máquinas de estados, rede do switch, validação dos requisitos e resultados de uma execução real | [**TR-05 v1.3**](documentos/TR-05_Modulo5_CEP_v1.3.pdf) |

A versão 1.3 é a que descreve o código deste repositório.

---

## 2. Visão geral da solução

O módulo tem duas partes, que rodam no mesmo computador e se comunicam por UDP:

- **5b, gerador (`M5.Gerador`):** simula as 300 mil casas de Uberlândia. Cada casa normal manda uma telemetria a cada 10 s, o que dá cerca de 30 mil pacotes por segundo. O usuário cria eventos (áreas sem energia) no mini-mapa ou pelo gerador aleatório. As casas do evento mandam uma queda, e quando o evento é apagado, mandam uma retomada.
- **5a, CEP (`M5.Cep`):** recebe esses pacotes, aplica as duas regras CEP e manda ao Módulo 3 as mensagens de alarme.

```text
 5b (300 mil casas)                     5a (regras CEP)                          Módulo 3 (mapa)
 telemetria, queda, retomada  ───────►  T1 → T2 / T3 → T4  ───────────────────►  ALARME, ATUALIZAÇÃO, FIM
 UDP unicast 127.0.0.1:54005            mesmo computador                         UDP broadcast na rede
 ≈ 30 mil pacotes por segundo                                                    poucas mensagens, em partes
```

O 5b transforma um evento em muitos pacotes, um por casa. O 5a faz o caminho inverso: recebe os muitos pacotes, descobre que são um evento e avisa o Módulo 3 com um alarme só.

---

## 3. Regras CEP

| Parâmetro | Valor | Significado |
|---|---|---|
| N | 50 casas | Casas diferentes no grupo para abrir o alarme |
| R | 100 m | Distância para duas quedas serem vizinhas (eps do DBSCAN) |
| minPts | 3 | Vizinhas mínimas para uma queda ser central no DBSCAN |
| T | 10 s | Janela de tempo do grupo |
| P | 90% | Retomadas necessárias para encerrar o alarme |

- **Regra 1, abrir o alarme (thread T2).** As quedas são agrupadas por um DBSCAN incremental. Quando um grupo chega a 50 casas dentro de 10 s, o ALARME sai na hora. As quedas seguintes entram no mesmo alarme e geram ATUALIZAÇÕES, no máximo uma por segundo. Um alarme tem até 20.000 casas. Acima disso, as quedas formam um alarme de continuação.
- **Regra 2, encerrar o alarme (thread T3).** Cada retomada tira a casa da lista e a área encolhe no mapa. Com 90% das casas de volta, sai o FIM. Os 90%, em vez de 100%, toleram a perda de pacotes do UDP.
- **Quedas isoladas** (uma casa sem energia sozinha) são tratadas como ruído pelo DBSCAN e expiram em 10 s, sem alarme.

O detalhamento, com os exemplos e as alternativas ao DBSCAN que foram consideradas, está na seção 3.4 do [TR-05 v1.3](documentos/TR-05_Modulo5_CEP_v1.3.pdf).

---

## 4. Threads e máquinas de estados

**5a:** quatro threads de trabalho e a thread da interface. Elas conversam por filas (`BlockingCollection`), sem uma chamar a outra.

| Thread | Função |
|---|---|
| T1 Recepção | Lê o socket, descarta os inválidos, conta os perdidos pelo `numPct` e separa quedas e retomadas |
| T2 Regra 1 | DBSCAN e abertura de alarmes, em lotes de até 5.000 quedas |
| T3 Regra 2 | Retomadas e encerramento dos alarmes |
| T4 Envio | Divide as mensagens em partes de 1.200 bytes e manda ao Módulo 3, com teto de 2.000 partes/s |

**5b:** 4 threads de telemetria (75 mil casas cada), uma thread por evento ativo (até 50), a thread do gerador aleatório e a da interface.

As duas partes são controladas por máquinas de estados hierárquicas: E1–E6 no 5a, com o ciclo de cada alarme (A1–A6) dentro do estado Operando, e G1–G5 no 5b, com a telemetria e os eventos em paralelo.

<p align="center"><img src="documentos/imagens/maquina_estados_m5.png" width="85%" alt="Máquinas de estados do 5a e do 5b"></p>

---

## 5. Comunicação

| Fluxo | Transporte | Endereço padrão |
|---|---|---|
| 5b → 5a | UDP unicast, um JSON por pacote (128 a 141 bytes) | `127.0.0.1:54005` |
| 5a → Módulo 3 | UDP broadcast, JSON em partes de até 1.200 bytes | `255.255.255.255:53005` (configurável) |

Mensagens ao Módulo 3: `INICIO_SESSAO_CEP`, `SESSAO_CEP` (a cada 10 s, com os alarmes ativos), `ALARME_CEP`, `ATUALIZACAO_CEP` e `FIM_ALARME_CEP`.

Na apresentação, os módulos rodaram em computadores ligados por um switch. O 5a mandou as mensagens para o broadcast da rede do switch, `192.168.0.255`, na porta `5003` combinada com a turma (comando na seção 7).

---

## 6. Estrutura do repositório

```text
.
├── README.md                  este arquivo
├── documentos/
│   ├── TR-05_Modulo5_CEP_v1.0.pdf … v1.3.pdf    as quatro versões do documento
│   └── imagens/               figuras usadas neste README
└── M5/                        código (solução .NET)
    ├── README.md              papel de cada projeto e de cada arquivo
    ├── M5.slnx                solução que junta os cinco projetos
    ├── M5.Comum/              biblioteca usada pelos outros projetos
    ├── M5.Gerador/            5b: gerador de pacotes, com tela
    ├── M5.Cep/                5a: CEP, com tela
    ├── M5.Ferramentas/        capturador (faz o papel do Módulo 3) e injetor de pacotes de teste
    └── M5.Testes/             177 testes automáticos
```

O papel de cada arquivo está em [M5/README.md](M5/README.md).

---

## 7. Como executar

É preciso o SDK do .NET 10. Os comandos rodam dentro da pasta `M5/`.

```bash
dotnet build M5.slnx                  # compila os cinco projetos
dotnet test M5.slnx                   # roda os 177 testes automáticos

dotnet run --project M5.Cep           # tela do 5a (clique em Iniciar)
dotnet run --project M5.Gerador       # tela do 5b (gera as casas e liga a telemetria)
```

Para testar sem o Módulo 3, o capturador faz o papel dele, num terceiro terminal:

```bash
dotnet run --project M5.Ferramentas -- capturador
```

Na rede do switch, como na apresentação:

```bash
dotnet run --project M5.Cep -- --broadcast 192.168.0.255 --porta-m3 5003
```

As duas partes também têm um modo de console (`--console`), usado nas medições. Os comandos estão em [M5/README.md](M5/README.md).

---

## 8. O que foi testado

### Testes automáticos

**177 testes** (xUnit), que rodam sem rede externa e sem monitor. Eles cobrem:

- as regras CEP, com os cenários de uso do documento (alarme na 50ª queda, FIM na 85ª retomada de 94, quedas isoladas, união de grupos, alarme de continuação)
- a recepção (pacotes inválidos, perdidos, repetidos, as 300 mil casas)
- o envio ao Módulo 3 (formato, partes, teto de envio, perda e recuperação)
- o gerador (casas, eventos sobrepostos, telemetria, concorrência entre threads)
- as máquinas de estados (falhas de socket, Parar, Sair, Tentar novamente)
- as duas telas, abertas sem monitor com cliques simulados

A tabela por arquivo está em [M5/README.md](M5/README.md#testes-automáticos).

Alguns testes usam threads e sockets de verdade e dependem de tempo. Numa máquina muito carregada, um deles pode falhar uma vez e passar na execução seguinte.

### Medições de desempenho

Feitas em modo Release, num Apple M1 (8 núcleos), com o capturador no lugar do Módulo 3.

| Requisito | Critério | Resultado |
|---|---|---|
| Carga | 300 mil casas a cada 10 s, sem perdas | 609 s de carga: 18.006.092 pacotes recebidos, **0 perdidos**, ≈ 29.600 pacotes/s |
| Tempo do alarme | Menos de 100 ms entre a 50ª queda e o alarme pronto | 37 alarmes: **máximo de 76,0 ms**, média de 10,5 ms, mediana de 3,3 ms |
| FIM com perdas | O FIM sai mesmo com 10% das retomadas perdidas | Evento de 94 casas com 9 retomadas descartadas: **FIM emitido** |
| Contagem de perdidos | Descartar 1 a cada 1.000 pacotes mostra ≈ 0,1% | **0,1%** de perdidos em regime |
| Alarme grande | Evento de 18.533 casas | 0 perdidos, alarme em 16,2 ms, 5.233 partes enviadas sem erro, lista completa no capturador em ≈ 4,5 s |

### Integração com o Módulo 3

- **Teste local com o programa do Módulo 3 (02/12/2026):** 24 mensagens e 437 partes enviadas, as mesmas 24 e 437 aplicadas pelo Módulo 3, sem perdas nem rejeições. Os dois tipos de FIM (retomadas e parada do 5a) foram reconhecidos.
- **Apresentação (08/12/2026):** os módulos rodaram em computadores diferentes, ligados pelo switch, com o 5a mandando para `192.168.0.255:5003`.

### Teste manual das telas

Todos os comandos foram conferidos pela tela, sem o Módulo 3 ligado: criar e apagar eventos pelo mini-mapa, o gerador aleatório, os limites de casas, Parar e Iniciar, Sair com alarmes ativos e a recuperação de erro com Tentar novamente.

---

## 9. Telas

As imagens são de uma execução com seis eventos: cinco do gerador aleatório e um criado no mini-mapa.

**5b (gerador):** 29.593 pacotes/s de telemetria. 295.931 telemetrias mais 4.069 casas em evento somam exatamente 300.000.

<p align="center"><img src="documentos/imagens/tela_5b_gerador_eventos.png" width="85%" alt="Tela do 5b"></p>

**5a (CEP):** 300.000 de 300.000 casas conferidas, 0 perdidos. Os seis eventos viraram cinco alarmes, porque dois eventos vizinhos foram unidos pelo DBSCAN num alarme de 775 casas. O último alarme ficou pronto 3,4 ms depois da 50ª queda.

<p align="center"><img src="documentos/imagens/tela_5a_operacao_alarmes.png" width="85%" alt="Tela do 5a"></p>

**5a, histórico de recepção:** pacotes recebidos em janelas de 10 s, com as quedas na janela em que cada evento foi criado.

<p align="center"><img src="documentos/imagens/tela_5a_historico_recepcao.png" width="85%" alt="Histórico de recepção do 5a"></p>

Mapa de fundo do mini-mapa: © colaboradores do OpenStreetMap.
