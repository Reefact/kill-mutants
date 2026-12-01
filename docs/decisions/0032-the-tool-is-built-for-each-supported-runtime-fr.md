# DEC0032 | L'outil est compilé pour .NET 10 et pour .NET 11, et le runtime de la machine choisit sa version

## Statut

| Date | Statut | Note | Compte rendu lié |
|---|---|---|---|
| 2026-12-01 | Proposé | Première rédaction | |
| 2026-12-01 | Accepté | À la demande du mainteneur | |

## Contexte

KillMutants est distribué comme outil .NET, le paquet `KillMutants`, compilé pour `net10.0` seul,
sans politique de roll-forward. Un outil compilé pour une version majeure du runtime ne démarre que là
où ce runtime est installé : une machine qui a le runtime .NET 11 et pas le .NET 10 ne peut pas le
lancer.

.NET 11 est sorti le 2026-11-10, avec son SDK 11.0.100. Le mainteneur a demandé, le 2026-12-01, que
KillMutants tourne sur .NET 10 ou sur .NET 11 (#135).

Ce que l'outil mesure est une autre question que ce sur quoi il tourne. Le 2026-12-01,
`Reefact/slugger`, passé entièrement en `net11.0` et compilé avec le SDK 11.0.100, a été mesuré par
l'outil tel qu'il est livré, tournant sur le runtime .NET 10 : les mêmes 48 mutants `Linq` qu'en
`net10.0`, aucun refusé par le compilateur. L'outil référence Roslyn 5.12, le compilateur que livre le
SDK 11.0.100, ce qui explique qu'il lise C# 15. Le même run, avec l'outil forcé sur le seul runtime
.NET 11 (`DOTNET_ROLL_FORWARD=LatestMajor`), a rendu le même verdict sur chaque mutant.

Exécuter l'outil et mesurer un projet demandent deux choses différentes : la première un runtime
pour lequel l'outil est compilé, la seconde un SDK qui connaît le framework du projet, et une machine
peut avoir un runtime sans aucun SDK. Le SDK avec lequel l'outil compile est le premier `dotnet`
qu'il résout. Lancé par `dotnet killmutants.dll`, c'est l'installation depuis laquelle il tourne,
puisque .NET résout un `dotnet` sans chemin depuis le dossier du processus avant le `PATH` : un run
depuis une installation qui ne contient que le SDK 10 a refusé un projet `net11.0` avec `NETSDK1045`
alors que le SDK 11 était en tête du `PATH`. Installé comme outil, la commande n'est à côté d'aucun
`dotnet`, et c'est le `PATH` qui décide.

Microsoft documente le roll-forward vers une version majeure ultérieure comme possible et ne promet
pas qu'une application s'y comporte de la même façon. Un paquet d'outil .NET peut porter une version
compilée par framework cible, et le SDK qui l'installe choisit celle que le runtime installé sait
exécuter.

Le dépôt s'impose `TreatWarningsAsErrors` avec les analyseurs à `latest-recommended`, et chaque
workflow qui le compile installe le SDK `10.0.x`. Son `global.json` fixe le SDK `10.0.100` avec
`latestFeature`. `ci-preview.yml` compile et teste le dépôt sur la préversion .NET la plus récente,
comme un signal qui ne bloque pas ; le 2026-12-01 aucun canal n'est en préversion, .NET 11 étant
sorti.

## Décision

Dans ce contexte, nous décidons de compiler l'outil KillMutants pour `net10.0` et pour `net11.0`,
afin que le runtime installé sur la machine choisisse laquelle des deux s'exécute.

## Justification

La demande est que l'outil tourne sur l'un ou l'autre runtime, et une version par runtime y répond
sans s'appuyer sur une compatibilité que Microsoft ne promet pas : ce qui tourne sur .NET 11 est du
code compilé pour .NET 11, testé dessus, et vérifié par les analyseurs que cette version apporte.

La mesure en roll-forward montre que rien ne casse aujourd'hui, sur un dépôt, avec une famille. Elle
ne le montre pas pour chaque famille, chaque dépôt, ni le prochain correctif de l'un ou l'autre
runtime ; une version par runtime transforme cet espoir en quelque chose que la CI établit à chaque
changement.

La décision règle le runtime sur lequel l'outil tourne, et seulement cela. Mesurer un projet
`net11.0` demande toujours un SDK qui connaît `net11.0`, qu'un runtime n'apporte pas et que l'outil
résout quelle que soit la version de lui-même qui tourne : les deux exigences restent distinctes, et
la seconde reste où elle était, au SDK que l'outil trouve.

## Alternatives envisagées

### Alternative 1 — Statu quo : `net10.0` seul

* **Description :** l'outil garde une seule version compilée, pour .NET 10, et exige ce runtime.
* **Pourquoi rejetée :** une machine qui n'a que .NET 11 ne peut pas lancer l'outil, ce qui est
  précisément le cas que nomme la demande.

### Alternative 2 — Une version pour `net10.0`, autorisée à passer à une version majeure ultérieure

* **Description :** le paquet garde une seule version compilée et déclare `RollForward` à `Major`,
  pour qu'elle tourne sur .NET 11 quand .NET 10 est absent.
* **Pourquoi rejetée :** elle fonctionne sur le seul run mesuré, mais elle exécute du code .NET 10 sur
  un runtime dont Microsoft ne promet pas qu'il se comporte de la même façon, et rien dans la CI
  n'établirait que c'est le cas. Elle laisserait aussi l'outil démarrer sur une future version majeure
  que personne n'a testée.

## Conséquences

### Positives

* L'outil tourne sur une machine qui a .NET 10, .NET 11, ou les deux.
* Chaque version est compilée, analysée et testée pour le runtime sur lequel elle tourne.

### Négatives

* Compiler le dépôt exige le SDK 11, puisque le SDK 10 ne sait pas cibler `net11.0` : chaque
  contributeur, et chaque workflow qui compile, en a besoin.
* La compilation et les suites de tests tournent une fois par framework cible, ce qui allonge la CI.
* Chaque nouvelle version majeure de .NET que l'outil prend en charge est un framework cible de plus,
  ajouté à la main.

### Risques

* Du code peut compiler pour un framework et pas pour l'autre, ou les analyseurs de l'un peuvent
  signaler ce que l'autre accepte, et imposer une condition là où le code n'en avait pas.
* Les suites de tests peuvent passer sur un runtime et échouer sur l'autre, pour une raison qui tient
  au runtime plutôt qu'à l'outil.

### Actions de suivi

* Passer `global.json` et chaque workflow qui compile au SDK 11, et faire tourner les tests sur les
  deux runtimes.
* Dire dans le README sur quels runtimes l'outil tourne.
* Dire clairement, quand un SDK refuse le framework d'un projet avec `NETSDK1045`, avec quel `dotnet`
  l'outil a compilé et comment il l'a trouvé, pour que le développeur sache quel SDK changer.
* Garder le Roslyn que référence l'outil au moins à la version du compilateur du SDK le plus récent
  pris en charge.
