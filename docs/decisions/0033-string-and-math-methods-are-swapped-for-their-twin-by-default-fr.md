# DEC0033 | `StringMethod` et `MathMethod` échangent par défaut une méthode avec sa jumelle, d'après les listes de Stryker.NET, et `Math.Min` et `Max` quittent `Linq`

## Statut

| Date | Statut | Note | Compte rendu lié |
|---|---|---|---|
| 2026-12-02 | Proposé | Première rédaction | |
| 2026-12-02 | Accepté | À la demande du mainteneur | |

## Contexte

DEC0024 a donné au catalogue une règle qui échange un appel avec sa contrepartie seulement quand
celle-ci se lie à une **jumelle** : une méthode du même type conteneur, qui renvoie le même type de
la même façon. La règle ne nomme aucune classe : chaque mutant qu'elle produit compile, et une
méthode propre à l'utilisateur n'est échangée que si son type déclare la contrepartie avec la même
forme. DEC0027 a mis la famille `Linq`, la seule qui applique cette règle, dans le catalogue par
défaut.

La liste de `Linq` contient `Min` ↔ `Max`, et `System.Math` déclare les deux avec la même forme : la
famille échange donc déjà `Math.Min` et `Math.Max`. Ni le README ni l'architecture ne le disent, et
`--without Linq` retire ces mutants avec ceux de LINQ. Les `Min` et `Max` d'`Enumerable`, de
`Queryable` et d'`ImmutableArrayExtensions` sont des méthodes d'extension ; ceux de `Math`, de
`MathF` et des types numériques, `int.Max` ou `double.Min`, sont des méthodes statiques qui n'en
sont pas. L'issue #79 demande si la règle doit atteindre les méthodes qui choisissent un côté, un
sens ou une casse sur `string` et dans `Math`, et nomme les questions qu'une décision doit trancher
: quelles méthodes, le risque de mutants équivalents, où ranger ces méthodes, par défaut ou
optionnelles, et la portée non documentée de `Math.Min` et `Max`.

Stryker.NET a deux mutateurs pour ces méthodes, lus dans son code source. Tous deux sont à son
niveau `Advanced`, donc aucun ne tourne par défaut, et aucun n'écarte un site où l'échange ne peut
pas changer le résultat. Son mutateur de chaînes fait douze échanges, et seulement sur `string` :
`StartsWith` ↔ `EndsWith`, `TrimStart` ↔ `TrimEnd`, `ToUpper` ↔ `ToLower`, `ToUpperInvariant` ↔
`ToLowerInvariant`, `PadLeft` ↔ `PadRight`, `IndexOf` ↔ `LastIndexOf`. Son mutateur mathématique ne
mute que les appels à `System.Math` : chaque fonction trigonométrique devient sa forme hyperbolique
et ses deux voisines (`Sin` → `Sinh`, `Cos`, `Tan` ; `Acos` → `Acosh`, `Asin`, `Atan` ; et ainsi
pour les douze), `Exp` → `Log`, `Log` → `Exp`, `Pow`, `Pow` → `Log`, `ReciprocalEstimate` →
`ReciprocalSqrtEstimate`, `ReciprocalSqrtEstimate` → `ReciprocalEstimate`, `Sqrt`, et les paires
`Floor` ↔ `Ceiling`, `BitIncrement` ↔ `BitDecrement`, `MinMagnitude` ↔ `MaxMagnitude`. Il ne mute ni
`Math.Min` ni `Math.Max`.

Un prototype a ajouté à la liste de `Linq`, sous la règle des jumelles, les échanges de chaînes de
Stryker, `IndexOfAny` ↔ `LastIndexOfAny` et `Floor` ↔ `Ceiling`, et a été lancé avec `--mutators
Linq` sur `Reefact/slugger`, `Reefact/enum-member-name-binding`, `Reefact/first-class-errors` et
`Reefact/just-dummies`. Les 120 mutants des nouvelles méthodes ont donné 76 tués, 38 survivants et 6
sans couverture. Chaque survivant a été lu : 14 sont des tests manquants, 3 sur slugger, 4 sur
first-class-errors et 7 sur just-dummies, et 24 sont équivalents. 20 des 24 sont des `IndexOf` ou
`LastIndexOf` qui servent à savoir si un élément est présent, `x.IndexOf(c) >= 0` ou `< 0` : une
première occurrence et une dernière existent ensemble, donc l'échange ne peut pas changer la
réponse. Deux sont des `Floor` ↔ `Ceiling` dans le `DecimalGrid` de just-dummies, où la ligne
suivante déplace l'index du seul pas dont l'arrondi peut l'écarter. Deux sont un `IndexOf` sur un
élément présent une seule fois. Les tests manquants sont de vrais trous : un `TrimEnd('.')`, deux
alignements `PadRight`, un `EndsWith(separator)` qui protège d'un répertoire voisin comme
`out-evil`, une vérification d'adresse e-mail jamais testée avec deux `@`, un `LastIndexOf('.')` sur
des noms imbriqués, une sonde de culture `TextInfo.ToLower('I')`. Comme la règle des jumelles ne
nomme aucune classe, le prototype a aussi atteint l'`IndexOf` d'une liste et le `ToLower` de
`TextInfo`. Les résultats sont sur #79.

Un second prototype a ajouté à la liste de `Linq` la liste mathématique de Stryker, avec `Floor` ↔
`Ceiling`, `MinMagnitude` ↔ `MaxMagnitude` et `BitIncrement` ↔ `BitDecrement`, et a été lancé sur
just-dummies à `512e95c`, `tools/` exclu comme lors du premier run. `Floor` ↔ `Ceiling` a produit
trois mutants : un tué, à `DecimalConstraintState.cs:217`, et les deux équivalents de `DecimalGrid`.
`BitIncrement` ↔ `BitDecrement` en a produit deux, sur `Half`, qu'aucun test n'atteint. Les
fonctions trigonométriques et `Exp`, `Log` et `Pow` n'en ont produit aucun : tous leurs appels dans
ce dépôt sont dans `tools/`, donc aucune mesure ne dit comment elles se comportent. Une fonction
trigonométrique et chacune des fonctions par lesquelles Stryker la remplace coïncident en peu de
points de leur domaine, comme `Exp` et `Log`. `Math.Min` et `Math.Max` ont produit 54 mutants, comme
ils le font déjà sous `Linq` : 40 tués, 10 survivants, 3 sans couverture, 1 timeout.

Un test de présence ne compare l'index qu'à `0` ou à `-1`, d'une façon qui sépare trouvé de non
trouvé : `>= 0`, `< 0`, `> -1`, `<= -1`, `== -1`, `!= -1`. `== 0` et `> 0` ne sont pas des tests de
présence : ils demandent où est l'élément, et l'échange peut changer leur réponse.

Un appel est un `Floor` ou un `Ceiling` d'entier quand son argument est un entier converti en
`double` ou en `decimal`, ou une constante sans partie fractionnaire ; les deux méthodes renvoient
alors la même valeur. La même forme d'argument ne dit rien d'une valeur fractionnaire calculée à
l'exécution, comme celle de `DecimalGrid`.

Le nom d'une famille fait partie de la ligne de commande et de chaque `--with`, `--without` ou
`mutators` enregistré dans `killmutants.json`. Une série reprise est refusée quand son plan nomme un
autre catalogue (DEC0015) : un changement du catalogue par défaut empêche une série de continuer à
travers lui, comme celui de DEC0027. Le mainteneur a demandé que le travail parte de ce que fait
Stryker.NET et l'améliore, que les méthodes de `string` et les méthodes mathématiques aient chacune
leur famille, `StringMethod` et `MathMethod`, que les deux tournent par défaut, et que `Math.Min` et
`Max` quittent `Linq`. Sur les fonctions trigonométriques et `Exp`, `Log` et `Pow`, qu'aucun run n'a
mesurées, le mainteneur a choisi de les garder dans la famille par défaut et d'écrire qu'elles ne
sont pas mesurées.

## Décision

Dans ce contexte, nous décidons que deux familles par défaut, `StringMethod` et `MathMethod`,
échangent un appel avec sa jumelle d'après les listes de chaînes et de mathématiques de Stryker.NET,
élargies par `IndexOfAny` ↔ `LastIndexOfAny` et par le `Min` ↔ `Max` d'une méthode statique qui
n'est pas une extension, repris de `Linq`, et écartent une recherche d'index lue seulement comme un
test de présence et un `Floor` ou un `Ceiling` d'entier.

## Justification

Les listes de Stryker sont le point de départ parce qu'elles sont la réponse établie à « quelles
méthodes choisissent un côté », et la mesure montre où elles ne suffisent pas. Sa liste de chaînes,
sous la règle des jumelles, a trouvé de vrais trous sur trois dépôts sur quatre, et la seule paire
qui a fait du bruit, `IndexOf` ↔ `LastIndexOf`, l'a fait sous une seule forme, visible dans la
syntaxe : un test de présence. Écarter cette forme retire 20 des 24 équivalents du premier run et
garde chaque trou que la paire a trouvé ; c'est ce qui rend acceptable d'en faire une famille par
défaut, quand Stryker garde ses deux mutateurs désactivés par défaut et ne filtre rien. `IndexOfAny`
↔ `LastIndexOfAny` a la même forme et reçoit le même filtre.

Le filtre de `Floor` et `Ceiling` écarte le seul cas où l'échange est équivalent par construction,
un argument entier ; l'échange lui-même est gardé parce qu'il a trouvé un trou. Les équivalents de
`DecimalGrid` n'ont pas cette forme, et ce document ne prétend pas que le filtre les retire.

La règle des jumelles est gardée telle que DEC0024 l'a fixée, sans nommer de classe, plutôt que la
restriction de Stryker à `string` et `System.Math` : c'est ainsi que le premier run a atteint
l'`IndexOf` d'une liste et une sonde de culture sur `TextInfo`, et que le second a atteint
`Half.BitIncrement`. Chaque mutant compile toujours.

Les fonctions trigonométriques et `Exp`, `Log` et `Pow` restent dans la famille par défaut, sans
mesure. Un appel est remplacé par une fonction qui coïncide avec lui en peu de points : un test qui
atteint l'appel et vérifie son résultat distingue les deux ; et ces méthodes ne coûtent rien dans un
projet qui ne les appelle pas.

Une famille par genre de méthode, plutôt qu'une `Linq` élargie, parce que le nom est ce qu'un
utilisateur écrit dans `--without` : un projet qui veut faire taire les échanges de chaînes ne doit
pas perdre ceux de LINQ, et `Linq` échange déjà `Math.Min` et `Max` sans le dire. Les déplacer dans
`MathMethod` rend le nom vrai, et la frontière entre les deux familles est une que la liaison trace
déjà : une méthode d'extension relève de LINQ, une méthode statique qui n'en est pas relève de
l'arithmétique. Puisque le catalogue par défaut change de toute façon, et qu'une série refuse de
continuer à travers ce changement, c'est le changement où la portée d'une famille peut bouger au
moindre coût.

## Alternatives envisagées

### Alternative 1 — Statu quo

* **Description :** laisser les méthodes de `string` et de `Math` sans mutation, à part `Math.Min`
  et `Max` sous `Linq`.
* **Pourquoi rejetée :** le premier run a trouvé quatorze trous que le catalogue ne voit pas, dans
  du code d'analyse, de chemins et de normalisation, et `Linq` continue d'échanger des méthodes de
  `Math` sous un nom qui ne le dit pas.

### Alternative 2 — Le comportement de Stryker.NET tel quel

* **Description :** les mêmes listes, limitées à `string` et `System.Math`, désactivées par défaut,
  sans filtre.
* **Pourquoi rejetée :** désactivée par défaut, une famille n'est pas vue par la plupart des
  utilisateurs (DEC0020, DEC0027) ; limitée à deux classes, elle manque les cas de la liste et de
  `TextInfo` que la règle des jumelles a atteints ; sans filtre, les tests de présence d'`IndexOf`
  sont l'essentiel de ce que la famille signale.

### Alternative 3 — Élargir la liste de `Linq`

* **Description :** ajouter les méthodes à `Linq`, comme l'ont fait les deux prototypes.
* **Pourquoi rejetée :** `--without Linq` ferait taire les échanges de chaînes et de mathématiques
  avec ceux de LINQ, et une famille nommée `Linq` contiendrait l'essentiel des échanges de méthodes
  du catalogue.

### Alternative 4 — Les fonctions trigonométriques et `Exp`, `Log`, `Pow` optionnelles, ou mesurées d'abord

* **Description :** les garder hors de la famille par défaut jusqu'à ce qu'un run sur du code qui
  les appelle, comme `tools/` de just-dummies, les ait mesurées.
* **Pourquoi rejetée :** le mainteneur a choisi de les garder par défaut et d'écrire qu'elles ne
  sont pas mesurées : une fonction et son remplacement coïncident en peu de points, et ces méthodes
  ne coûtent rien là où elles ne sont pas appelées.

## Conséquences

### Positives

* Un test dont l'entrée ne distingue pas un côté, une casse ou un sens de l'autre est signalé, dans
  le code où un mauvais côté est un vrai bogue.
* Chaque mutant compile, et les tests de présence qui faisaient l'essentiel du bruit ne sont pas
  générés.
* `--without StringMethod` et `--without MathMethod` font taire chaque genre séparément, et
  `--without Linq` ne fait plus taire que LINQ.

### Négatives

* Le score de chaque projet bouge.
* Une série commencée avant ce changement ne continue pas à travers lui (DEC0015).
* Un projet qui retirait `Math.Min` et `Max` avec `--without Linq`, ou qui lance `--mutators Linq`
  pour les obtenir, doit désormais nommer `MathMethod`.
* Le genre d'équivalent de `DecimalGrid`, un arrondi absorbé par la ligne suivante, atteint toujours
  le lecteur.

### Risques

* Les fonctions trigonométriques et `Exp`, `Log` et `Pow` peuvent faire du bruit sur du code qui les
  appelle, ce qu'aucun run n'a montré.
* Une conversion de casse sur un texte déjà normalisé en amont, une entrée d'un seul caractère ou un
  élément présent une seule fois peuvent produire des équivalents qu'aucun filtre ne reconnaît.
* Un type propre à l'utilisateur qui déclare les deux noms d'une paire avec des sens sans rapport
  produit un mutant qui compile et ne demande rien.

### Actions de suivi

* Implémenter les deux familles dans le catalogue par défaut, avec les deux filtres, et déplacer
  `Math.Min` et `Max` de `Linq` vers `MathMethod`.
* Mettre à jour l'aide, le README, le tableau du catalogue dans `architecture-en.md` et
  `architecture-fr.md` et le CHANGELOG, en disant qu'une série ne continue pas à travers le
  changement.
* Mesurer `MathMethod` sur du code qui appelle les fonctions trigonométriques, `Exp`, `Log` et
  `Pow`, et consigner les chiffres sur #79.
