# Código do Módulo 5

Solução .NET 10 com cinco projetos. A visão geral do módulo e os resultados estão no [README principal](../README.md).

```text
M5.Gerador (5b) ──┐
M5.Cep (5a) ──────┤
M5.Ferramentas ───┼──► usam M5.Comum
M5.Testes ────────┘

5b ── UDP 127.0.0.1:54005 ──► 5a ── UDP broadcast ──► Módulo 3
```

| Projeto | Tipo | Função |
|---|---|---|
| [`M5.Comum`](M5.Comum) | Biblioteca | Formato do pacote 5b → 5a, mensagens ao Módulo 3, área do mapa e portas, conversão de coordenadas, índice espacial, log |
| [`M5.Gerador`](M5.Gerador) | Programa (5b) | Simula as 300 mil casas: telemetria, eventos, gerador aleatório, tela com mini-mapa |
| [`M5.Cep`](M5.Cep) | Programa (5a) | Recepção, regras CEP, envio ao Módulo 3, tela de operação |
| [`M5.Ferramentas`](M5.Ferramentas) | Programa de teste | Capturador (faz o papel do Módulo 3) e injetor de pacotes inválidos, perdidos e repetidos |
| [`M5.Testes`](M5.Testes) | Testes (xUnit) | 177 testes automáticos dos outros quatro projetos |

As regras de negócio (DBSCAN, contagem de eventos por casa, escolha das casas, divisão em partes) ficam em classes que não abrem socket nem criam thread. Assim os testes rodam os cenários sem rede.

---

## Arquivos

### M5.Comum

| Arquivo | Função |
|---|---|
| `PacoteEvento.cs` | Pacote 5b → 5a: um JSON por datagrama com `idCasa`, `codEvento` (0 telemetria, 1 queda, 2 retomada), `lat`, `lon`, `timestamp` e `numPct`. Lê e valida o pacote recebido |
| `MensagensM3.cs` | Mensagens do 5a ao Módulo 3 no formato combinado: início de sessão, sessão, alarme, atualização e fim |
| `Recorte.cs` | Área do mapa combinada com o Módulo 3 (≈ 5,3 × 4,5 km em Uberlândia) e as portas |
| `Geo.cs` | Conversão de latitude e longitude para metros e distância entre dois pontos |
| `GradeCelulas.cs` | Índice espacial em quadrados de lado R: acha as casas a até R metros de um ponto olhando só 9 quadrados |
| `RegistroLog.cs` | Log em arquivo com buffer, na pasta `logs/`, guardando só os 10 arquivos mais recentes |
| `MedidorProcessador.cs` | Uso do processador do próprio programa, em % da máquina |

### M5.Gerador (5b)

| Arquivo | Função |
|---|---|
| `Program.cs` | Ponto de entrada: abre a tela ou, com `--console`, lê comandos digitados |
| `ConfiguracaoGerador.cs` | Todos os valores configuráveis do 5b (número de casas, período, limites dos eventos, portas) |
| `MaquinaGerador.cs` | Máquina de estados G1–G5: cria e para as threads e guarda a lista de eventos ativos |
| `Logica/Cadastro.cs` | As 300 mil casas (id e posição), geradas uma vez a partir de uma semente fixa |
| `Logica/ContagemEventos.cs` | Quantos eventos cobrem cada casa e o `numPct` dela. Decide se sai telemetria, queda ou retomada |
| `Logica/EscolhaCasas.cs` | Escolhe as casas de um evento novo (todas, sorteadas ou vizinhas) e recusa pedidos fora dos limites |
| `Threads/Telemetria.cs` | As 4 threads de telemetria, cada uma com 75 mil casas, espalhando os envios ao longo dos 10 s |
| `Threads/Evento.cs` | Uma thread por evento: manda as quedas, espera o pedido de apagar e manda as retomadas |
| `Threads/GeradorAleatorio.cs` | Cria eventos com centro sorteado e quedas isoladas, um por intervalo |
| `Rede/IEnviador.cs` | Interface de envio, para os testes trocarem o socket por um envio falso |
| `Rede/EnviadorUdp.cs` | Envio real por UDP ao 5a, um socket por thread |
| `Rede/EnviadorComDescarte.cs` | Descarte proposital de pacotes, usado só nas medições de perdidos |
| `Tela/App.axaml`, `Tela/App.axaml.cs` | Aplicação Avalonia do 5b |
| `Tela/JanelaGerador.axaml`, `.axaml.cs` | Tela do 5b: estado, telemetria, criação de eventos, lista de eventos ativos e gerador aleatório |
| `Tela/MiniMapa.cs` | Mini-mapa do recorte: eventos ativos e o círculo do evento novo, desenhado com dois cliques |
| `Tela/RuasOsm.cs` | Ruas do OpenStreetMap no fundo do mini-mapa, baixadas uma vez para a pasta `mapa/` |

### M5.Cep (5a)

| Arquivo | Função |
|---|---|
| `Program.cs` | Ponto de entrada: abre a tela ou, com `--console`, lê comandos digitados. Lê `--broadcast` e `--porta-m3` |
| `ConfiguracaoCep.cs` | Todos os valores configuráveis do 5a (N, R, T, P, minPts, portas, limites de envio) |
| `MaquinaCep.cs` | Máquina de estados E1–E6: cria, inicia e para as threads T1 a T4 |
| `Threads/T1Recepcao.cs` | T1: lê o socket, valida, confere o `numPct` e separa quedas e retomadas nas filas |
| `Threads/T2Regra1.cs` | T2: aplica a regra 1 às quedas, em lotes |
| `Threads/T3Regra2.cs` | T3: aplica a regra 2 às retomadas, em lotes |
| `Threads/T4Envio.cs` | T4: monta o JSON, divide em partes e manda ao Módulo 3 |
| `Logica/Agrupamento.cs` | Regra 1: DBSCAN incremental, abertura de alarmes e alarme de continuação |
| `Logica/Encerramento.cs` | Regra 2: encerra o alarme quando 90% das casas voltaram |
| `Logica/Alarme.cs` | Um grupo de quedas, do candidato ao alarme: lista de casas, centro e raio |
| `Logica/TabelaAlarmes.cs` | Junta as duas regras atrás de uma trava, porque a T2 e a T3 mexem nos alarmes ao mesmo tempo |
| `Logica/ControleNumPct.cs` | Conta os perdidos pelo `numPct` de cada casa e confere as 300 mil casas |
| `Logica/FilaSaida.cs` | Decide o que sai agora para o Módulo 3: uma atualização por segundo, FIM na hora, reenvio periódico |
| `Logica/DivisorPartes.cs` | Divide um alarme em partes de até 1.200 bytes |
| `Logica/TetoEnvio.cs` | Limita o envio a 2.000 partes por segundo, com rajada de até 100 |
| `Logica/HistoricoRecepcao.cs` | Junta os pacotes recebidos em janelas de 10 s para a aba de histórico |
| `Tela/App.axaml`, `Tela/App.axaml.cs` | Aplicação Avalonia do 5a |
| `Tela/JanelaCep.axaml`, `.axaml.cs` | Tela do 5a: estado, parâmetros, recepção, alarmes ativos, histórico e envio |
| `Tela/GraficoRecepcao.cs` | Gráfico dos pacotes recebidos por segundo nos últimos 60 s |

### M5.Ferramentas

| Arquivo | Função |
|---|---|
| `Program.cs` | Escolhe a ferramenta pelo primeiro argumento |
| `Capturador.cs` | Faz o papel do Módulo 3: escuta a porta, junta as partes, mantém o mapa de alarmes e grava cada parte num `.jsonl` |
| `Injetor.cs` | Manda ao 5a pacotes que o 5b nunca manda: inválidos, perdidos e repetidos |

### M5.Testes

| Arquivo | Testes | O que cobre |
|---|:---:|---|
| `AgrupamentoTestes.cs` | 35 | Regras CEP com os cenários do documento (C2 a C13), tabela de alarmes com várias threads, threads T2 e T3 e máquina do 5a |
| `RecepcaoTestes.cs` | 30 | Controle do `numPct`, T1, histórico de recepção e máquina E1–E6 (erros, Parar, Sair, Tentar novamente) |
| `EnvioTestes.cs` | 26 | Formato das mensagens, divisão em partes, teto de envio, fila de saída, T4, capturador e injetor |
| `GeradorTestes.cs` | 44 | Cadastro, eventos sobrepostos, escolha das casas, telemetria, gerador aleatório, máquina G1–G5 e descarte proposital |
| `ComumTestes.cs` | 16 | Pacote, conversão de coordenadas, grade, log e medidor de processador |
| `TelasTestes.cs` | 9 | As duas telas abertas sem monitor, com cliques simulados e imagem salva |
| `Falsos/EnviadorFalso.cs` | — | Envio falso que guarda os pacotes numa fila para o teste conferir |

Os 160 métodos de teste dão 177 casos, porque alguns rodam com mais de um conjunto de dados.

---

## Como executar

Requisito: SDK do .NET 10. Os comandos rodam nesta pasta.

```bash
dotnet build M5.slnx
dotnet test M5.slnx
```

### Com as telas

```bash
dotnet run --project M5.Cep          # 5a: abre em Pronto, clique em Iniciar
dotnet run --project M5.Gerador      # 5b: gera as casas e liga a telemetria sozinho
```

Na primeira vez, o mini-mapa baixa as ruas do OpenStreetMap para a pasta `mapa/`. Sem internet, ele funciona sem o fundo.

### Com o console

```bash
dotnet run --project M5.Cep -- --console         # comandos: iniciar, parar, tentar, status, ajuda, sair
dotnet run --project M5.Gerador -- --console     # comandos: criar, apagar, aleatorio, parar, iniciar, status, ajuda, sair
```

Exemplo no 5b: `criar -18.919 -48.277 1000 vizinhas 94` cria um evento de 94 casas. O ALARME sai na 50ª queda, e `apagar 1` faz o FIM sair na 85ª retomada (90%).

### Opções

| Programa | Opção | Efeito |
|---|---|---|
| 5a | `--broadcast <ip>` | Endereço do broadcast ao Módulo 3 (padrão `255.255.255.255`) |
| 5a | `--porta-m3 <porta>` | Porta do Módulo 3 (padrão `53005`) |
| 5a | `--completo` | Grava no log também cada telemetria |
| 5b | `--k <n>` | Número de threads de telemetria (padrão 4) |
| 5b | `--descartar <n>` | Deixa de enviar 1 a cada n pacotes (medição de perdidos) |
| 5b | `--descartar-retomadas <n>` | Deixa de enviar 1 a cada n retomadas |

### Ferramentas de teste

```bash
dotnet run --project M5.Ferramentas -- capturador                    # faz o papel do Módulo 3
dotnet run --project M5.Ferramentas -- capturador --perder-alarme    # perde de propósito o 1º ALARME
dotnet run --project M5.Ferramentas -- injetor invalidos 7           # com o 5b fechado
dotnet run --project M5.Ferramentas -- injetor perdidos
dotnet run --project M5.Ferramentas -- injetor repetidos
```

Os logs ficam em `logs/`, criada ao rodar.
