# ChestRadar 1.3.3 — versão local otimizada

Base: ChestRadar 1.3.0 de XelStudio; otimizações locais 1.3.1; diferenciação visual de baús do Quality 1.3.3. Código recuperado da DLL instalada; versão não oficial e não publicada. Créditos originais mantidos no pacote.

## Comportamento

- Baús normais: nome original e amarelo padrão (Colors / Chest).
- Baús do Quality: nome original, com [Quality] somente quando necessário, e ciano padrão (Colors / QualityChest).
- Cor aplicada a texto, contorno, quadrado de fallback e ícone nativo dos baús.
- ShowNames continua controlando nome e sufixo; o restante das configurações permanece igual.
- Detecção pela classe real da tabela de loot, sem dependência obrigatória do Quality e sem buscar objetos adicionais na cena. Baús camuflados que o Quality converte para essa tabela também são reconhecidos. Não revela a qualidade do item sorteado.

As otimizações anteriores foram mantidas: registros nativos no lugar de buscas globais, caches de alvo/renderizador/texto, coleções reutilizadas e distância quadrática.

## Correções 1.3.3

- Remove marcações de texto do TextMeshPro dos nomes antes de desenhá-los no radar. Exemplo: Shrine of Blood (+<style=cShrine>$582</style>) vira Shrine of Blood (+$582).
- Não adiciona [Quality] quando o nome já contém a palavra Quality, inclusive em caixa diferente ou dentro de marcação de cor.
- Mantém a limpeza e a identificação do nome em cache; mudanças de distância/preço não reprocessam as marcações.
- 14 novos casos de regressão de texto passaram. As cores anteriores continuam iguais.

## Build e testes

.NET SDK 8, assemblies do jogo instalado e BepInEx. Sem pacotes NuGet para execução.

```powershell
dotnet build src/ChestRadar.csproj -c Release -p:GameManaged="PATH/TO/Managed" -p:BepInExCore="PATH/TO/BepInEx/core"
```

Testes offline usam Mono.Cecil 0.11.4 como ferramenta de desenvolvimento:

```powershell
dotnet run --project tests/Verify.csproj -c Release -p:CecilPath="PATH/TO/Mono.Cecil.dll" -- "src/bin/Release/netstandard2.1/ChestRadar.dll" "PATH/TO/ORIGINAL/ChestRadar.dll" "src/ChestRadar/ChestRadarPlugin.cs" "PATH/TO/Managed" "PATH/TO/BepInEx/core" "PATH/TO/ItemQualities.dll"
```

Resultado local: build Release sem erros/avisos; 286 verificações offline aprovadas, com 223 chamadas às APIs instaladas resolvidas. Inclui manutenção da configuração anterior, reconhecimento opcional do Quality 0.8.5, rejeição de classes de mesmo nome em outro namespace, texto/cache e ausência de dependência obrigatória do Quality.

Não houve teste em jogo, visual, de FPS/frametime ou multiplayer. Os renderizadores permanecem em cache enquanto o alvo existe; mods que alteram sua hierarquia visual em tempo real precisam de validação. Contornos e textos contínuos ainda têm custo de renderização.

## Instalação

Com o jogo fechado, substitua somente ChestRadar.dll em BepInEx/plugins/XelStudio-ChestRadar pelo arquivo do ZIP. Preserve ivan.ChestRadar.cfg e mantenha apenas uma cópia do plugin ativa. O novo Colors / QualityChest será criado ao iniciar. Nenhuma instalação foi feita automaticamente.


## Copyright

Copyright © 2026 GliOcchi. All rights reserved.

Except as permitted by applicable law or GitHub's Terms of Service, obtain
prior written permission from GliOcchi before publishing or redistributing
this project's original source code, modified forks, rebuilds, or binaries.

Third-party components remain subject to their respective licenses.
