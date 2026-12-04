# Backlog de robustesse — cas limites hérités de Stryker.NET

Stryker.NET est sur le terrain depuis des années, et ses cicatrices sont de la connaissance. Ce
fichier est la manière dont nous héritons de cette connaissance **par les spécifications et les
tests** plutôt que par l'architecture.

La méthode, pour chaque complexité de Stryker qui paraît étrange, excessivement défensive ou
historique :

1. chercher les tests qui couvrent le comportement ;
2. chercher les issues GitHub associées ;
3. chercher, lorsque cela apporte de l'information, la PR ou le commit qui l'a introduit ou corrigé ;
4. comprendre le bug, le cas limite ou la contrainte qui l'a motivé ;
5. seulement ensuite, déterminer si cette contrainte existe encore pour C#, .NET moderne et xUnit 4.

Une complexité n'est pas écartée parce qu'elle paraît excessive. Elle n'est écartée qu'une fois que
l'on sait nommer ce contre quoi elle protégeait et démontrer que la menace a disparu. Quand la menace
subsiste, nous la reproduisons sous forme de test de non-régression qui nous est propre, même si
notre implémentation du mécanisme est entièrement différente.

**Vocabulaire des statuts.** `COUVERT` — un test KillMutants échoue si le comportement régresse.
`OUVERT` — compris, reproduit, pas encore traité. `ASSUMÉ` — compris et délibérément non traité, avec
la raison consignée.

---

## RB-001 — Une mutation doit changer le kind du nœud, pas seulement le token · COUVERT

**Ce que fait Stryker.** `BinaryExpressionMutator` construit toujours un nœud neuf via
`SyntaxFactory.BinaryExpression(kind, …)` et ne rattache qu'ensuite la trivia du token d'origine
(`Mutators/BinaryExpressionMutator.cs:60-62`). Leur note de conception en donne la raison sans
détour : *« Changing the token changes the text representation, but the compiled version will retain
the original operator! »* (`docs/technical-reference/Mutation Orchestration Design.md:33`).

**Pourquoi cela existe.** Roslyn lie et émet à partir du kind du nœud. Ne remplacer que le token
produit un arbre qui *s'affiche* `age > 18` mais émet l'IL de `age >= 18`.

**Est-ce toujours d'actualité ?** Entièrement. C'est une propriété de Roslyn, pas une contrainte
héritée. Reproduit indépendamment lors de la conception de ce projet, au niveau IL : la variante par
token émettait `clt`, identique à l'original, là où le remplacement de nœud émettait `cgt`.

**Pourquoi c'est le pire mode de défaillance connu.** Le mutant compile, le rapport paraît juste, les
tests passent, et il est consigné **Survived** — une lacune inventée dans la suite de tests de
l'utilisateur. La vérification du baseline (DEC0005) ne peut pas l'attraper, puisqu'elle protège
contre les faux *positifs*.

**Ce que la garantie dit réellement.** Non pas « la syntaxe mutée diffère » — c'est précisément ce
qu'une réécriture du seul jeton réussit — mais *le programme émis diffère*. La vérification compare
l'assembly émis dans son entier plutôt que les seuls corps de méthode : changer un littéral de chaîne
peut laisser l'IL identique octet pour octet (`ldstr` garde son index de tas) alors que le programme
diffère manifestement ; comparer le fichier couvre aussi les tas de métadonnées.

**Ce dont cette comparaison dépend, et comment elle a un temps échoué.**
`CSharpCompilationOptions` met `Deterministic` à `false` par défaut, et le corpus construisait ses
extraits sans le régler. Mesuré sur Roslyn 5.9 : deux émissions d'un programme *identique* diffèrent
alors, car l'identifiant de version de module et l'horodatage de l'en-tête sont générés à neuf à
chaque fois. La comparaison signalait donc tout mutant comme différent — y compris un qui ne changeait
rien — et la garantie passait sans rien démontrer. Le vrai pipeline n'a jamais été concerné : la ligne
de commande du compilateur que rapporte MSBuild porte `/deterministic+`. Avec le déterminisme, le
fichier est fonction du seul programme ; mesuré : un même programme émet des assemblies identiques
octet pour octet à travers un reformatage, un commentaire ajouté et un chemin de fichier différent, et
aucun flux de débogage n'est émis, donc rien ne transporte de positions source.

**Nos tests.** Chaque famille du catalogue porte un test
`Every_replacement_carries_the_kind_it_prints` — `ComparisonOperatorMutatorTests`,
`LogicalOperatorMutatorTests`, `BooleanLiteralMutatorTests` — et le garde-fou comportemental se
trouve dans
`ProjectCompilationTests.A_mutant_emits_an_assembly_that_actually_differs_from_the_baseline` et dans
`CatalogueCorpusTests.Every_proposed_mutant_changes_the_emitted_program` sur tout le corpus. La règle
est énoncée dans le contrat `IMutator` pour que chaque nouveau mutateur en hérite, et imposée
structurellement par `BinaryOperatorMutator`, qui construit les remplacements par kind pour toute la
famille. **Tout mutateur ajouté au catalogue doit être couvert par une assertion équivalente.**

**Et le garde-fou du garde-fou.** Une vérification qui ne voit jamais passer que de vrais mutants
n'est pas une preuve : deux tests la soutiennent donc.
`The_same_compilation_emits_the_same_bytes_twice` vérifie la précondition au lieu de la supposer.
`A_token_only_rewrite_is_rejected_although_the_syntax_shows_a_mutation` construit délibérément
l'erreur exacte de cette entrée — un jeton d'opérateur échangé sur un nœud qui garde son kind
d'origine —, vérifie que la syntaxe affiche bien `>` là où il y avait `>=`, et exige de la
vérification qu'elle réponde que rien n'a changé. Retirer `WithDeterministic(true)` fait échouer ces
deux tests, et seulement eux : la garantie du corpus, elle, passe toujours — c'est exactement ainsi
que le trou est resté invisible.

---

## RB-002 — Les générateurs de source produisent du code absent de la liste des sources · COUVERT

**Ce que fait Stryker.** Exécute le driver de génération, et le réexécute après chaque
`ReplaceSyntaxTree` (`Compiling/CsharpCompilingProcess.cs:360-364`). Il détecte aussi les projets
épinglant un compilateur plus récent que le sien et le signale nommément (`ReferencesNewerCompiler`,
`Buildalyzer/IAnalyzerResultExtensions.cs:115-120`).

**Pourquoi cela existe.** `CscCommandLineArgs` liste les générateurs sous `/analyzer:` mais **pas**
leur sortie parmi les sources — le compilateur la produit pendant le build.

**Est-ce toujours d'actualité ?** Oui, et plus qu'avant : `[GeneratedRegex]`, `[JsonSerializable]`,
`[LibraryImport]`, Mapperly, Refit et les minimal APIs ASP.NET Core reposent tous sur des
générateurs. Reproduit : un projet avec une propriété partielle `[GeneratedRegex]` échouait au
baseline sur `CS9248` alors qu'il compilait parfaitement sous `dotnet build`. Même la ligne de
commande de notre fixture triviale porte huit assemblys `/analyzer:` ; le projet à générateur en
porte sept réels.

**Notre comportement.** `SourceGenerators` charge chaque générateur nommé sur la ligne de commande et
l'exécute via `CSharpGeneratorDriver`, avec les vrais fichiers `.editorconfig` / `.globalconfig`
fournis au compilateur et les `AdditionalFiles` du projet, afin qu'un générateur lisant des
propriétés MSBuild voie les mêmes valeurs que lors d'un vrai build.

**Régénéré par mutant, et mesuré plutôt que supposé.** La sortie d'un générateur peut dépendre du
code muté : le driver est donc réexécuté pour chaque mutant au lieu de réutiliser sa sortie. Mesuré
sur le projet à sept générateurs : la première exécution coûte environ une seconde, chaque suivante
**1,4 ms**, contre 60 ms pour l'émission et environ 600 ms pour exécuter les tests. La correction est
ici quasiment gratuite, donc aucune approximation n'était nécessaire. On aboutit au même comportement
que Stryker, mais pour une raison vérifiée sur cette plateforme plutôt qu'héritée.

**Le code généré est compilé, jamais muté.** Les arbres générés doivent être dans la compilation que
lisent les mutateurs — un modèle sémantique qui ne voit pas les types générés répond faux à la
question de liaison — mais ils sont exclus de la mutation par leur chemin. Verrouillé par un test
vérifiant que chaque mutant provient du fichier écrit à la main, puisque le moteur de regex généré
regorge de comparaisons et d'arithmétique que personne n'a écrites et que personne ne peut corriger.

**Un analyseur impossible à charger est nommé.** Généralement un projet épinglant un Roslyn plus
récent que celui de KillMutants, qui ne contribue alors silencieusement rien. Ces assemblys sont
consignés et signalés avec notre version de Roslyn, plutôt que de ressortir en « KillMutants n'a pas
pu compiler votre projet ».

**Nos tests.**
`MutationTestingEndToEndTests.A_project_that_depends_on_a_source_generator_is_mutated_and_tested`,
qui échoue sur `CS9248` si le driver cesse de s'exécuter.

---

## RB-003 — Un hôte de test qui plante doit coûter un mutant, pas le run · COUVERT

**Ce que fait Stryker.** Maintient une fixture dédiée à cela
(`integrationtest/…/StrykerFeatures/StackOverflow.cs`), une branche spécifique dans
`Mutants/Mutant.cs:45-51`, et un indicateur `IsAlive` pour « initialisé mais le processus a disparu »
(`AssemblyTestServer.cs:44-51`).

**Pourquoi cela existe.** Une mutation peut retirer le cas de base d'une récursion. La
`StackOverflowException` qui en résulte ne peut pas être interceptée et tue le processus avant
qu'aucun résultat ne soit écrit.

**Est-ce toujours d'actualité ?** Oui. C'est une propriété du CLR, pas de VSTest.

**Notre comportement.** Le runner renvoie `TestRunOutcome.FromCrash` au lieu de lever une exception.
La session décide ensuite selon le contexte : pendant la vérification du baseline, un plantage
interrompt le run avec un message clair, car plus rien en aval ne serait fiable ; pour un mutant, il
est consigné `Killed`, puisque le baseline a déjà prouvé que l'hôte tourne proprement sans mutation —
le plantage est donc imputable à la mutation.

**Nos tests.** `XUnitTestRunnerTests.A_host_that_writes_no_result_file_is_reported_rather_than_thrown`,
`TestRunOutcomeTests.A_crashed_run_is_neither_a_pass_nor_an_empty_run`.

---

## RB-004 — Les avertissements-en-erreurs doivent être entièrement neutralisés · COUVERT

**Pourquoi cela compte.** Une mutation rend fréquemment du code inatteignable (CS0162) ou une
variable inutilisée (CS0219). Si cela fait toujours échouer la compilation, le mutant est consigné
`CompileError` et retiré du dénominateur, ce qui sous-évalue silencieusement le score pour une raison
étrangère aux tests.

**Le piège.** `WithGeneralDiagnosticOption(Default)` efface `/warnaserror+` mais laisse
`SpecificDiagnosticOptions` intact. Vérifié sur Roslyn 5.9 : après cet appel,
`/warnaserror+:CS0162,CS0219` associe toujours les deux à `Error`.
`<WarningsAsErrors>nullable</WarningsAsErrors>` est courant dans les vrais projets, et la ligne de
commande de notre propre fixture porte `/warnaserror+:NU1605,SYSLIB0011`.

**Notre comportement.** Toute entrée valant `Error` est rétrogradée en `Warn`. Les suppressions
issues de `/nowarn:` sont préservées — l'utilisateur les a silencées délibérément, et le respecter ne
peut pas nous coûter un mutant.

**Nos tests.** `WarningsAsErrorsTests`.

---

## RB-005 — Les constantes de compilation ne peuvent pas être mutées de façon observable · COUVERT

**Ce que fait Stryker.** Maintient une liste de constructions à ne pas muter couvrant `const`, les
arguments d'attribut et les membres d'énumération.

**Pourquoi cela existe.** C# copie ces valeurs dans chaque *site d'appel* au moment où le
consommateur est compilé.

**Est-ce toujours d'actualité ?** Oui — c'est une règle du langage. Vérifié : muter
`const Limit = 18` en `99` puis remplacer l'assembly laisse un consommateur déjà compilé lire toujours
`18`. Une nuance mérite d'être consignée : le code *de la bibliothèque elle-même* observe bien la
nouvelle valeur ; c'est spécifiquement le consommateur — donc le projet de test — qui ne la voit pas.

**Impact.** Un tel mutant survivra à coup sûr, quelle que soit la qualité des tests. Le générer
fabriquerait une lacune sur laquelle l'utilisateur ne peut pas agir et abaisserait le score sans
raison.

**Notre comportement.** `MutationSite.IsObservable` exclut les champs et variables locales `const`,
les valeurs de paramètres par défaut, les arguments d'attribut et les membres d'énumération. Ils sont
ignorés, pas rapportés.

**Nos tests.** `MutationSiteTests`.

---

## RB-006 — L'injection ne résiste pas à un arrêt brutal · COUVERT

**Pourquoi cela existe.** Un run tué par SIGKILL ou par un job CI annulé ne peut pas faire son
ménage : il laisse un assembly muté dans le répertoire de sortie du développeur. Stryker souffre de
la même plaie et se contente de la journaliser
(`ProjectComponents/TestProjects/TestProjectsInfo.cs:51-58`).

**Comment nous l'avions d'abord corrigé, et pourquoi cela a changé.** Prendre en charge un assembly
restaurait d'abord toute sauvegarde abandonnée. Cela fonctionnait, mais c'était une règle à retenir.

La parallélisation l'a rendue inutile. Chaque worker travaille désormais depuis une copie privée du
répertoire de sortie des tests : **KillMutants n'écrit plus du tout dans la sortie de build du
développeur**. Un run qui meurt en cours de route ne laisse qu'un répertoire temporaire. Le mode de
défaillance disparaît par construction plutôt que par nettoyage, ce qui est la meilleure sorte de
correction : il n'y a plus de règle à oublier.

---

## RB-007 — Un projet multi-cible produit une ligne de commande par framework · COUVERT

**Pourquoi cela existe.** Interroger MSBuild sur un projet visant plusieurs frameworks sans préciser
lequel donne une réponse pour un framework indéterminé. Des mutants pourraient alors être émis contre
un framework que le projet de test ne charge jamais.

**Notre comportement.** Un projet à muter est toujours résolu contre le framework du projet de test
qui l'atteint, épinglé explicitement sur les deux requêtes MSBuild. Un *projet de test* qui en vise
plusieurs est refusé avec un message les nommant ainsi que l'option qui lève le refus, plutôt que d'en
choisir un en silence et de rapporter un score pour un framework que l'utilisateur n'a pas choisi —
chacun demanderait sa propre exécution, sa propre sortie et son propre verdict. `--target-framework`
nomme celui sur lequel il tourne (DEC0021) ; un projet de test qui n'offre pas la valeur arrête
l'exécution lui aussi, au lieu de sortir du rapport sans qu'on le voie. Une exécution partielle lit
l'état antérieur d'une telle suite pour le même framework : la compilation externe n'a pas de
`TargetFramework`, donc une référence qui en dépend en est absente, et un changement qui retire cet
arc passerait sans que la bibliothèque ait été vue perdre sa suite.

**Le framework est celui pour lequel le projet de test charge la bibliothèque, pas le sien.** Une
suite `net10.0` qui référence une bibliothèque visant `netstandard2.0` seulement charge le build
`netstandard2.0`, et demander d'analyser cette bibliothèque « pour `net10.0` » arrêtait l'exécution
sur NETSDK1005, une cible qu'elle n'a jamais eue. Toute bibliothèque `netstandard2.0` sous une suite
moderne la rencontrait. Le framework est désormais celui que NuGet a négocié, lu dans le
`project.assets.json` de la suite — références transitives comprises — et seulement quand la
bibliothèque ne déclare pas le framework de la suite : une correspondance exacte l'emporte et rien
n'est lu. La suite est restaurée d'abord, pour la configuration de l'exécution et qu'un résultat de
restauration existe ou non : celui d'un build antérieur nomme des frameworks qu'une bibliothèque
modifiée depuis n'offre plus, et s'y fier retombe sur le framework même que cette négociation existe
pour éviter. Quand le fichier ne peut pas répondre, le framework de la suite est utilisé, comme avant.

**Cette entrée a été fausse pendant un temps, et cela mérite d'être consigné.** « Épinglé
explicitement sur la requête MSBuild » était vrai de la requête sur les *faits* d'un projet et faux
de la requête sur sa *ligne de commande de compilation*, qui ne nommait aucun framework. Une revue
automatique de la pull request d'ouverture l'a trouvé. La conséquence n'est pas celle que cette
entrée prévoyait : une compilation externe ne répond pas pour un framework indéterminé, elle répond
une liste vide et sort en code zéro — mesuré contre le SDK .NET 10 — si bien que
`CscCommandLine.Parse` la refusait et que l'exécution s'arrêtait en accusant une compilation qui
avait réussi. Une bibliothèque visant deux frameworks était tout simplement inmutable.

La leçon porte sur ce document plutôt que sur MSBuild. COUVERT avait été écrit d'après la conception
et non d'après un test, et rien ici n'exerçait un projet multi-cible avant que
`tests/fixtures/multitarget` n'existe. Une entrée qui affirme qu'un défaut est traité doit nommer ce
qui le retient.

**Nos tests.** `MultiTargetedProjectTests.A_library_built_for_several_frameworks_is_mutated_for_the_one_its_tests_load`,
contre une bibliothèque construite pour `netstandard2.0;net10.0` et un projet de test qui en charge
un seul.

---

## RB-008 — L'exclusion des fichiers générés repose uniquement sur le chemin · COUVERT

**Pourquoi cela compte.** Muter du code généré produit des constats sur lesquels le développeur ne
peut pas agir : la réponse à « ce mutant a survécu » est de modifier un gabarit, un schéma ou le
générateur de quelqu'un d'autre. Cela enfouit aussi les vrais constats sous des centaines d'autres.

**Ce qui manquait.** La règle était `.g.cs`, `.g.i.cs` et tout ce qui se trouve sous `obj/` — des noms
et des répertoires, qui n'attrapent que ce à quoi nous avons pensé. Un projet avec un
`BaseIntermediateOutputPath` personnalisé place ses intermédiaires ailleurs ; T4 écrit sa sortie à
côté du gabarit ; protobuf et les concepteurs resx ont leurs propres conventions ; et le prochain
générateur nommera sa sortie comme bon lui semble.

**Ce que fait Stryker.NET.** `GeneratedCodeFilterExtension` (`MutantFilters/`) reconnaît
`*.designer.cs` par le nom et, surtout, un marqueur `<auto-generated` ou `<autogenerated` dans le
commentaire de tête du fichier — une règle que son en-tête attribue à StyleCopAnalyzers. Ni leur règle
ni la nôtre n'était un sur-ensemble de l'autre : ils avaient l'en-tête et `.designer.cs`, nous avions
`.g.cs` et `obj/`.

**La règle maintenant.** L'union, implémentée à partir de la convention et non de leur code.
L'en-tête est ce qui clôt l'entrée, car il voyage *avec* le fichier au lieu de décrire où il se
trouve — c'est précisément la raison d'être de la convention : le compilateur C# la lit pour taire les
avertissements d'analyseurs, et T4, protobuf, les concepteurs, XSD et EF l'émettent tous. Elle n'est
honorée qu'en tout début de fichier, avant tout code, comme la convention le spécifie ; un
commentaire plus bas est un commentaire.

**La moitié « chemin » était fausse sous Windows jusqu'à ce que la suite y tourne.** La règle sur
`obj/` était construite à partir du seul `Path.DirectorySeparatorChar` : sous Windows elle
reconnaissait donc `\src\obj\x.cs` et laissait passer `/src/obj/x.cs` — un séparateur que cette
plateforme accepte et que .NET traite comme équivalent. Mesuré sur un exécuteur Windows : un
`AssemblyInfo.cs` sous `obj` a été muté, et ses mutants rapportés comme survivants. La règle lit
désormais un chemin comme `PathFilter` et `ProjectDiscovery` le faisaient déjà, à travers les deux
séparateurs ; sous Unix les deux sont le même caractère, si bien qu'une contre-oblique reste un
caractère ordinaire dans un nom de fichier au lieu d'être promue séparateur.

Que la règle de l'en-tête aurait de toute façon attrapé ce fichier-là relève de la chance, pas de la
couverture. L'entrée dit COUVERT pour deux règles, et l'une d'elles ne fonctionnait que sur une
plateforme sur deux.

**Nos tests.** La suite `SourceFileTests`, en particulier
`A_file_that_declares_itself_generated_is_recognised_wherever_it_lives` — un nom ordinaire, hors
`obj`, reconnu sur son seul en-tête —, `The_header_only_counts_at_the_top_of_the_file` et
`A_path_written_with_the_platform_separator_is_recognised_too`, qui construit son séparateur à
l'exécution afin d'exercer le caractère de la plateforme qui le fait tourner.

---

## RB-009 — Conserver les artefacts de tous les mutants ne passera pas à l'échelle · ASSUMÉ

Consigné comme une inquiétude, puis mesuré. L'inquiétude se trompait sur ce qui est réellement
conservé, et la mesure le dit sans détour.

**Ce qui était supposé.** « Les arbres syntaxiques mutés, les tableaux d'octets émis et les
diagnostics par mutant sont tous conservés pendant tout le run. » Les assemblys émis ne le sont pas :
`EmitWith` les retourne dans une variable locale, le sandbox les écrit sur disque, et rien n'en garde
la référence. Ce qu'un mutant terminé conserve réellement, ce sont ses deux nœuds syntaxiques — dont
les nœuds verts sont partagés avec l'arbre que la compilation détient déjà —, un statut, et une chaîne
de diagnostics uniquement s'il n'a pas compilé.

**La mesure.** Empreinte mémoire résidente échantillonnée toutes les deux secondes sur un run complet
de `KillMutants.Core`, 384 mutants sur quatre cœurs :

| Moment du run | RSS |
|---|---|
| Démarrage | 39 Mo |
| Après le build des projets de test | 41 Mo |
| Après lecture des lignes de commande du compilateur | 47 Mo |
| Après construction de la compilation Roslyn et exécution des générateurs | 210 Mo |
| Début de la phase des mutants | 321 Mo |
| Fin de la phase des mutants | 399 Mo (pic 402 Mo) |

C'est la forme de la courbe qui tranche. Dans la phase des mutants, la RSS atteint 399 Mo au bout
d'une centaine de secondes puis reste entre 396 et 402 Mo pendant les 255 secondes restantes — environ
trois cents mutants de plus sans coût additionnel. Une rétention linéaire en nombre de mutants aurait
grimpé tout du long ; ce n'est pas le cas. La hausse qui se produit est le tas atteignant sa taille de
travail face aux tampons d'émission transitoires, dont l'essentiel atterrit sur le tas des grands
objets et est ensuite réutilisé.

**Pourquoi c'est assumé plutôt que corrigé.** Le coût fixe, c'est Roslyn : 280 Mo sur les 402 sont la
compilation, ses modèles sémantiques et sept générateurs de source, et ils sont là avant le premier
mutant. Réduire l'état par mutant ne déplacerait pas un chiffre déjà plat. Si une solution bien plus
grande montre un jour un profil croissant plutôt que plat, la mesure à refaire est celle-ci, et la
première chose à regarder est la compilation, pas les mutants.

---

## RB-010 — Une mutation peut transformer une boucle qui termine en boucle infinie · COUVERT

**Pourquoi cela existe.** Stryker dérive un délai maximal de l'exécution de référence et tue l'hôte
de test à l'expiration, pour une seule raison : une mutation peut empêcher une boucle de finir. Aucun
mutateur dédié n'est nécessaire pour l'atteindre. La famille arithmétique le fait déjà — réécrire
`value = value + 1` en `value - 1` rend une condition `while (value <= limit)` définitivement vraie.

**Notre comportement.** `TimeoutPolicy` dérive le budget en `baseline × facteur + marge`, par défaut
trois fois le baseline plus trente secondes. Ce défaut est délibérément généreux : un mutant
faussement rapporté en dépassement masque une vraie lacune des tests, ce qui est pire qu'attendre.
`ProcessRunner` tue tout l'arbre de processus à l'expiration, et le mutant est consigné `Timeout` —
compté comme une détection dans le score, puisqu'une mutation qui bloque la suite a bien changé le
comportement observable.

**Le piège, rencontré de plein fouet en écrivant le test.** La première fixture utilisait des
compteurs `int` et le mutant était rapporté *tué*, pas en dépassement. Le compteur décrémenté atteint
`int.MinValue`, repasse à `int.MaxValue`, et la condition devient fausse — la boucle finit donc après
environ deux milliards d'itérations, en une quinzaine de secondes. Élargir les compteurs en `long`
repousse le débordement à neuf trillions d'itérations. La leçon dépasse la fixture : **beaucoup de
mutants qui ressemblent à des boucles infinies ne sont que des boucles très lentes**, ce qui plaide
pour un budget conçu comme une échéance plutôt que comme une détection de non-terminaison.

**Nos tests.** `MutationTestingEndToEndTests.A_mutation_that_never_terminates_is_recorded_as_timed_out`
exécute le vrai outil sur un vrai projet et vérifie que le mutant arithmétique dépasse le délai
pendant que les trois autres sont tués.
`ProcessRunnerTests.A_process_that_never_finishes_is_killed_and_reported_as_timed_out` verrouille la
mise à mort elle-même, et `TimeoutPolicyTests` l'arithmétique du budget.

---

## RB-011 — Un mutant qui ne compile pas est un coût sans signal · COUVERT

**Pourquoi cela compte.** `"a" + "b"` est une concaténation ; `"a" - "b"` n'existe pas. Un mutateur
arithmétique qui la réécrirait produirait un mutant qui échoue à l'émission — résultat correct, mais
inutile, qui coûte de l'analyse et encombre le rapport.

**La réponse générale, plutôt qu'une liste.** Chaque mutateur binaire demande au compilateur si le
remplacement se lierait, via `GetSpeculativeTypeInfo`. Une seule règle rejette la concaténation de
chaînes, les types définissant un seul opérateur d'une paire, et tous les cas auxquels personne n'a
pensé — tout en laissant passer les délégués, où `+` et `-` existent tous deux.

**Le piège dans le piège.** Le test doit porter sur le **type** résultant, pas sur le symbole.
Vérifié sur Roslyn 5.9 : `a && b` réécrit en `a || b` se lie à un symbole *nul* — les opérateurs
conditionnels sur `bool` n'ont pas de méthode d'opérateur — tout en donnant le type `bool`. Une
vérification par symbole compile, passe une relecture rapide, et écarte silencieusement tous les
mutants logiques. Ce sont nos propres tests de famille qui l'ont attrapé.

**Nos tests.** `ArithmeticOperatorMutatorTests.String_concatenation_is_not_mutated`,
`A_type_that_declares_only_one_operator_of_the_pair_is_not_mutated`,
`A_type_that_declares_both_operators_is_mutated`, et la suite `LogicalOperatorMutatorTests`, qui est
ce qui échoue si la vérification régresse vers le symbole.

---

## RB-012 — Lire la ligne de commande du compilateur peut détruire la sortie de build · COUVERT

Découvert en faisant fonctionner les solutions multi-projets, et c'est le point le plus surprenant de
ce fichier. Deux options qui ressemblent à une isolation raisonnable sont en réalité nuisibles, et
aucune des deux n'échoue visiblement sur une solution mono-projet.

**`IntermediateOutputPath` est une propriété globale.** La rediriger pour garder les artefacts
générés hors du `obj` de l'utilisateur la propage à chaque projet référencé : la ligne de commande
pointe alors vers des assemblys de référence dans un répertoire où le compilateur n'a jamais eu le
droit de tourner. Tout projet ayant une référence de projet échoue en `FileNotFoundException` avant
même de pouvoir être muté.

**`CopyBuildOutputToOutputDirectory=false` supprime l'assembly construit.** La copie étant supprimée
et le compilateur sauté, le nettoyage incrémental de MSBuild voit un assembly qu'il n'a pas écrit et
le retire de `bin`. Vérifié : interroger `Core` supprimait
`Core/bin/Release/net10.0/Core.dll`, et la requête du projet suivant échouait en tentant de copier la
référence qui venait de disparaître.

**Notre comportement.** Aucune des deux options n'est utilisée. `CoreCompile` est forcé à se
réexécuter en supprimant le fichier de cache que lit sa vérification d'incrémentalité — un fichier que
MSBuild régénère — et la requête tourne *après* le vrai build, si bien que l'assembly intermédiaire
existe encore, que la copie réussit et que rien n'est nettoyé.

**Où vit cette connaissance, et pourquoi en hériter ne suffisait pas.** Stryker ne contient aucune de
ces propriétés ; il délègue tout le problème à Buildalyzer, dont `MsBuildProperties.DesignTime` est un
jeu d'une quinzaine de propriétés globales conçues pour aller ensemble — dont
`SkipCopyBuildProduct`, `BuildProjectReferences` et `UseCommonOutputDirectory` aux côtés du
`CopyBuildOutputToOutputDirectory` que nous avions pris seul. Extraire une propriété d'un ensemble
coordonné, voilà ce qui a produit le bug.

Mais appliquer ce jeu tel quel ne le corrige **pas**, ce qui a été mesuré et non supposé : avec les
propriétés design-time canoniques au complet, un des projets de la fixture renvoyait toujours une
ligne de commande vide et les assemblys construits étaient toujours supprimés de `bin`. La contrainte
de Buildalyzer n'est pas la nôtre : il analyse des projets et n'a jamais besoin que leur sortie de
build survive, là où KillMutants analyse un projet puis exécute les tests contre ces artefacts mêmes.
La leçon est donc plus tranchante que « lire la dépendance qu'on remplace » : en abandonnant une
dépendance on hérite de son espace de problèmes mais pas de ses cicatrices, et ses cicatrices peuvent
ne même pas convenir à notre problème.

**L'ordre est désormais une règle, pas un hasard.** Construire chaque projet de test, puis lire chaque
ligne de commande, puis injecter. MSBuild ne doit pas tourner avant le build, car la requête dépend de
sa sortie ; ni après l'injection, car `dotnet build` et `dotnet test` recopient tous deux l'assembly
d'origine par-dessus le mutant.

**Nos tests.** `MutationTestingEndToEndTests.Several_projects_and_several_test_suites_are_all_covered`,
qui part d'une arborescence propre et échoue si l'une des deux options revient.

---

## RB-013 — Le budget de timeout est mesuré à vide mais dépensé sous charge · COUVERT

Le budget par mutant est dérivé d'une exécution de baseline qui se fait sans rien d'autre en cours,
alors que les mutants sont ensuite testés avec jusqu'à `--parallel` frères se disputant la machine. Un
mutant sain mais lent pouvait dépasser son budget pour cette seule raison et être enregistré
`Timeout` — compté comme une **détection**, donc l'effet est de *gonfler* le score et non de le
déprimer. C'est la pire direction pour une erreur : la suite est créditée d'avoir attrapé quelque
chose qu'elle n'a jamais remarqué.

**Ce que coûte réellement la contention.** Mesuré sur une machine à quatre cœurs : quatre exécutions
concurrentes de la suite de la fixture, dominée par le démarrage, ont pris 0,444–0,514 s contre
0,431–0,444 s seule — 18 % de plus en queue, ce que le budget par défaut (trois fois la baseline plus
trente secondes) absorbe largement. Une suite limitée par le CPU n'a en revanche aucune borne de ce
genre, car l'hôte de test parallélise lui aussi en interne : la demande est le nombre de workers
multiplié par les threads de l'hôte, face aux cœurs disponibles.

**Les options, et pourquoi celle retenue n'est pas un plus gros nombre.** Faire dépendre le facteur du
parallélisme, mesurer la baseline sous charge, ou simplement élargir la marge rendent toutes un faux
timeout moins probable sans le rendre impossible, et chacune l'achète en rendant plus lente la
détection de toute vraie boucle infinie. Ré-exécuter les timeouts une fois les workers terminés
supprime la cause : à ce moment plus rien de notre fait ne tourne, donc un mutant qui dépasse encore
son budget est lent par lui-même. Le coût est une exécution supplémentaire par timeout, et les
timeouts sont rares — sur une suite où ils ne le sont pas, ce sont déjà les mutants qui dominent le
run.

**Ce que ce coût représente, et pourquoi on ne le réduit pas davantage.** #83 l'a mesuré sur
`just-dummies` : 21 boucles infinies parmi 5 645 mutants, confirmées l'une après l'autre en 33
minutes, soit 43 % du run. Une vraie boucle infinie va toujours jusqu'au bout de son budget : la
phase coûte donc un budget par timeout qu'elle relance, et aucune des façons de payer moins ne
garde la garantie. En relancer plusieurs à la fois ramène la contention que la phase existe pour
supprimer. Un budget plus court rend un faux timeout *plus* probable, la direction contre laquelle
cette entrée protège. Un budget multiplié par le nombre de mutants relancés ensemble ne fait rien
gagner, puisque chaque boucle tourne alors d'autant plus longtemps. Deux choses ont été faites à la
place. Un timeout atteint sans qu'aucun autre mutant tourne à côté de lui — tous avec un seul
worker, et les derniers d'une passe une fois les autres workers terminés — est déjà la mesure que
prendrait la confirmation, et il est cru sans seconde exécution. Et la phase dit, dès qu'elle
commence, combien de temps elle prendra environ si chaque mutant dépasse de nouveau le délai, pour
qu'une longue fin de run ne soit pas prise pour un blocage. Une estimation, pas un maximum : une
cible à plusieurs projets de test donne à chacun son propre budget.

**Nos tests.** `TimeoutConfirmationTests.A_timeout_that_does_not_reproduce_alone_is_not_believed`, qui
injecte un timeout dans le premier mutant exactement comme le ferait la contention, pendant qu'un
autre worker teste un mutant à côté de lui, et exige que le run atteigne malgré tout le vrai verdict
de ce mutant ; `A_timeout_that_does_reproduce_is_still_recorded`, pour que la confirmation ne
transforme pas silencieusement une vraie boucle infinie en survivant ; et
`A_timeout_reached_alone_is_not_run_again`, pour qu'un seul worker paie un budget par boucle infinie
et non deux.

---

## RB-014 — Le démarrage de processus est désormais le plancher · ASSUMÉ

Avec la sélection par couverture en place, l'exécution d'un mutant coûte environ 0,5 s de lancement
d'un hôte de test contre 0,12 s de test réel. Sélectionner moins de tests ne peut plus beaucoup
aider ; c'est le lancement qui domine.

Le levier évident suivant serait un hôte de test réutilisé à chaud, et il est **délibérément
refusé**. Stryker, qui les réutilise, a besoin de points explicites où ils sont
réinitialisés (`MicrosoftTestPlatformRunnerPool.cs:96,140`) ; il nous faudrait la même discipline, et
un assembly déjà chargé par un processus chaud n'est de toute façon pas relu depuis le disque. Un outil dont le seul
propos est de dire la vérité sur une suite de tests ne peut pas acheter de la vitesse avec un
mécanisme qui rapporte silencieusement des mutants comme tués alors qu'ils ne l'étaient pas.

Consigné comme assumé plutôt qu'ouvert : le coût est compris, l'alternative est comprise, et
l'arbitrage a été fait exprès.

---

## RB-015 — Un mutateur par suppression peut changer le type, pas seulement la valeur · COUVERT

Découvert en ajoutant la famille `NullCoalescing` au M9, et la raison pour laquelle cette famille
n'est pas la réécriture d'une ligne qu'elle paraît être.

**Pourquoi cela compte.** `a ?? b` est très souvent là pour *supprimer* la nullabilité plutôt que
pour fournir une valeur de repli. Retirer le repli laisse alors une expression d'un autre type :
`int total = count ?? 0` muté en `int total = count` est une erreur dure (CS0266), pas un mutant.
Pire, le cas des types référence n'est pas symétrique : `string s = name ?? ""` muté en
`string s = name` compile, parce que la plainte de nullabilité est un avertissement, et que les
avertissements sont déjà neutralisés pour les compilations de mutants par RB-004. Une règle naïve
produit donc silencieusement des mutants utiles dans une moitié des cas et des erreurs de compilation
dans l'autre.

**La règle.** Classifier la conversion que le compilateur devrait faire depuis le seul opérande
gauche vers ce qu'attendait le code environnant :
`ClassifyConversion(coalesce.Left, GetTypeInfo(coalesce).ConvertedType)`, et ne proposer la mutation
que si cette conversion existe et est implicite. Les cas d'élargissement restent mutables
(`object o = text ?? fallback`) et exactement les cas de suppression de nullabilité sont rejetés.

**Pourquoi pas la mutation miroir.** Réécrire `a ?? b` en `b` est tentant par symétrie, et n'est
délibérément pas fait : cela supprime l'opérande gauche et tout effet de bord qu'il porte, ce qui
transforme un signal de couverture manquante en un changement de comportement sans rapport. Le mutant
survivant serait vrai mais sans enseignement.

**Le cas voisin, même milestone.** `Conditional` échangeait les branches de `c ? a : b` (il force la
condition dans chaque sens depuis DEC0017), et un ternaire
dont les deux branches sont la même expression donnerait un mutant au comportement identique à
l'original : survie garantie, pour une raison qui ne dit rien des tests. Ceux-là sont écartés. La
vérification de liaison de cette famille a dû être *plus faible* que celle des binaires : un
conditionnel n'a pas nécessairement de type naturel — `flag ? 1 : null` n'en acquiert un que de sa
cible — donc un type nul ne doit pas être lu comme un échec, contrairement à ce que fait
`BinaryOperatorMutator`.

**Nos tests.** `NullCoalescingMutatorTests.A_fallback_that_removes_nullability_is_not_dropped`,
`A_left_operand_that_widens_to_the_expected_type_is_dropped`,
`ConditionalExpressionMutatorTests.A_ternary_with_identical_branches_is_not_mutated`,
`A_target_typed_conditional_is_mutated`, et le test de bout en bout
`Every_mutator_family_is_exercised_against_the_fixture`, qui échoue si une famille cesse de produire
des mutants contre un vrai projet.

---

## RB-016 — Une mutation ne doit pas laisser une déclaration orpheline · COUVERT

Découvert à la toute première exécution de KillMutants sur son propre code source, ce qui est
précisément la raison pour laquelle M10 l'a fait. Le problème est apparu deux fois, sous deux
déguisements différents, avant même qu'un seul mutant ait été testé.

**Le fait sous-jacent.** Une variable de motif ou une variable `out` n'est définie que
**conditionnellement** — « affectée quand cette expression est fausse » — et toutes les mutations que
fait cet outil sur une telle expression changent le moment où ses parties sont évaluées. Ceci, du C#
ordinaire et omniprésent dans ce dépôt :

```csharp
if (node is not BinaryExpressionSyntax binary ||
    !Replacements.TryGetValue(binary.Kind(), out IReadOnlyList<SyntaxKind>? replacements))
{
    yield break;
}
```

muté de `||` en `&&` laisse `binary` et `replacements` non affectées à chaque usage ultérieur :
`CS0165`. Même chose pour un ternaire : échanger les branches de
`d.TryGetValue(k, out var v) ? v : 0` déplace `v` dans la branche où elle n'a jamais été affectée.
Seize mutants du premier run de dogfooding étaient des erreurs de compilation, tous de cette forme.

**Le second déguisement, celui qui a arrêté le run.** La sonde de couverture efface le même état pour
une autre raison : `Hit(id, value)` retourne son argument, donc elle ne peut pas changer ce qu'une
expression *vaut*, mais l'affectation définie conditionnelle ne survit pas au passage par un appel de
méthode. Envelopper ce même `||` a produit dix `CS0165` répartis sur sept fichiers, et le build
instrumenté a échoué net : pas de couverture, pas de run, pas de rapport.

**Pourquoi c'était invisible jusqu'ici.** Le code des fixtures — comparaisons, arithmétique, un
ternaire, un `??` — ne contient aucune variable de motif. Toute cette famille était hors de portée des
fixtures. Seul du vrai code a des clauses de garde.

**Une règle, deux symptômes.** Une expression qui déclare une variable, où que ce soit en dessous,
n'est pas mutée. C'est vérifié une seule fois, à la génération, dans
`MutationSite.DeclaresAVariable` — et comme un site est par définition un nœud que remplace un
mutant, un nœud jamais muté n'est jamais instrumenté non plus. La défaillance d'instrumentation
disparaît par conséquence, sans règle propre.

La règle est délibérément grossière : toute déclaration sous le nœud, même une que personne ne relit
ensuite. Ce qu'elle coûte, c'est cette rare mutation ; ce qu'elle achète, c'est qu'aucune des deux
défaillances ne peut se reproduire.

**La seule frontière où elle s'arrête (#78).** « Même une dont la portée ne pourrait pas s'en
échapper », disait d'abord la règle, et la portée qui ne peut pas s'échapper est celle d'une lambda.
Sur `Reefact/enum-member-name-binding` à `bc6eda9`, `EnumContract.cs:184` s'écrit
`names.OrderByDescending(member => byClrName.TryGetValue(member, out object? value) ? PopCount(value) : 0)`,
et aucune famille n'avait de mutant nulle part sur la ligne — `Linq`, demandée, en a fait cinq sur le
projet et aucun ici, alors qu'`OrderBy` est sa jumelle et se lie. La variable `out` a pour portée la
lambda : remplacer l'appel, ou l'envelopper dans la sonde, ne change rien au moment où les parties
propres de la lambda sont évaluées, donc ni CS0165 ni l'échec du build instrumenté ne peuvent se
produire. Une lambda, une méthode anonyme ou une fonction locale strictement sous le nœud n'est donc
plus parcourue ; le nœud qui *est* la lambda déclare toujours ce qu'il déclare. Le ternaire à
l'intérieur de cette lambda est refusé comme avant, parce que la déclaration est dans sa propre
condition, sans frontière entre les deux. Le parcours de RB-030 s'arrête à la même frontière, pour
la même raison : une affectation dans une lambda ne rend jamais une variable définitivement affectée
en dehors. Stryker.NET a produit le mutant `OrderBy` et l'a déclaré survivant ; appliqué à la main,
la suite complète le tue avec trois échecs — un mutant perdu, pas un trou manqué, sur le genre de
ligne où `Linq` a ses mutants.

**Nos tests.** `MutationSiteTests.An_expression_that_declares_a_variable_is_not_mutated`, qui vérifie
aussi que les expressions ordinaires voisines de la garde sont toujours mutées — une règle qui
avalerait le fichier passerait un test plus faible.
`A_declaration_inside_a_lambda_does_not_refuse_the_expression_around_it` et
`An_assignment_inside_a_lambda_does_not_refuse_the_expression_around_it` tiennent la frontière des
deux côtés, et `A_linq_call_whose_lambda_declares_a_variable_is_mutated` est la ligne ci-dessus.

---

## RB-017 — La sonde ne peut pas accepter tous les types qu'un site peut avoir · COUVERT

Le frère de RB-016, et la raison pour laquelle son argument « un site jamais muté n'est jamais
instrumenté » ne clôt pas entièrement le sujet.

**Pourquoi cela compte.** L'enregistreur est `T Hit<T>(int id, T value)`, et C# n'autorise pas
n'importe quel type comme `T`. Vérifié sur le SDK .NET 10 :

```
error CS9244: The type 'Span<int>' may not be a ref struct or a type parameter allowing ref
              structs in order to use it as parameter 'T'
```

Une expression conditionnelle est un site de mutation, et `flag ? a : b` sur deux spans a exactement
ce type. Le cas est donc atteignable dans du code ordinaire et, contrairement à RB-016, la mutation
elle-même est parfaitement valide : c'est seulement la *mesure* qui ne peut pas s'exprimer.

**Pourquoi la réparation évidente est refusée.** `where T : allows ref struct` règle le problème en un
mot, et exige C# 13. La sonde est compilée dans le projet de l'**utilisateur**, dont nous ne
contrôlons pas la version de langage ;
[DEC0007](decisions/0007-measure-coverage-with-a-type-preserving-probe-fr.md) garde ce source délibérément
conservateur pour exactement cette raison. Acheter la couverture des spans au prix d'un refus de
tourner sur une version de langage plus ancienne est un mauvais échange.

**La règle.** Un site dont la valeur est un ref struct, un pointeur ou `void` ne porte pas
d'enregistreur. Ses mutants sont alors testés contre la suite complète : plus lent, jamais faux.
C'est ce qui fait que `CoverageMap.TestsReaching` répond trois choses au lieu de deux : une liste de
tests, une liste vide (mesuré, rien ne l'atteint — `NoCoverage`), et `null` (non mesuré — tout
exécuter). Confondre les deux dernières reviendrait à reporter `NoCoverage` sur du code que les tests
exercent réellement.

**Nos tests.** `MutationSitesTests.A_site_whose_value_is_a_ref_struct_carries_no_recorder`,
`An_ordinary_expression_still_carries_one`,
`Every_mutant_keeps_a_representative_and_every_site_lands_in_one_bucket`.

---

## RB-018 — Un générateur est rarement un seul fichier, et n'est pas le code du développeur · COUVERT

Découvert en construisant la fixture sur laquelle repose désormais cette entrée : un générateur de
source ayant son propre assembly d'appoint, référencé comme l'est un générateur empaqueté. Deux
défauts indépendants, dont chacun suffisait à rendre inutilisable un projet parfaitement ordinaire.

**La dépendance du générateur ne se chargeait pas.** `AnalyzerLoader.AddDependencyLocation` ne faisait
rien, au motif déclaré que « les dépendances se résolvent depuis le répertoire de l'analyseur, que le
contexte par défaut sonde déjà ». Mesuré sur le SDK .NET 10 : il ne le fait pas.
`AssemblyLoadContext.Default` résout les dépendances d'un assembly chargé via les chemins de sondage
de l'*hôte*, pas via le répertoire du fichier chargé ; le générateur levait donc
`FileNotFoundException` à l'initialisation. Roslyn le signale en `CS8784` — un **avertissement** — si
bien que le générateur ne contribuait silencieusement rien et que le projet échouait ensuite à
compiler faute du code qu'il aurait dû produire, avec une erreur accusant KillMutants d'une
reconstruction pourtant correcte. Mapperly, Refit et protobuf embarquent tous des assemblys
d'appoint : c'est la forme courante, pas un cas exotique.

Le correctif mémorise le répertoire de tout ce que Roslyn enregistre et sert les échecs depuis là,
via `AssemblyLoadContext.Default.Resolving`. Brancher le repli plutôt que charger avidement est ce
qui le rend sûr : l'événement ne se déclenche qu'après l'échec de la recherche normale, donc un
répertoire d'analyseur ne peut jamais l'emporter sur le `Microsoft.CodeAnalysis` de l'hôte, et
l'identité des types au travers de la frontière est préservée.

**Le générateur était muté.** Un générateur est référencé avec `OutputItemType="Analyzer"` et
`ReferenceOutputAssembly="false"` : il tourne dans le compilateur au moment du build, et son assembly
n'atteint jamais le répertoire de sortie du projet de test. La découverte suivait quand même la
référence, et le run mutait donc le code source du générateur. Chacun de ces mutants est
non-couvrable par construction : les tests n'exécutent pas ce code, et il n'y a aucun assembly à
remplacer dans le répertoire de sortie. Mesuré sur la fixture : dix mutants sur douze venaient du
générateur et, maintenant que les mutants non couverts comptent dans le score, ils faisaient tomber
un projet aux tests parfaitement bons de 100 % à 16,67 %. Les références de projet ne sont désormais
suivies que lorsqu'elles apportent un assembly que les tests chargeront.

**Ce que cela établit du support des générateurs, et ce que cela n'établit pas.** Un générateur dont
les assemblys d'appoint se trouvent à côté de lui sur la liste d'analyseurs du compilateur fonctionne
désormais. Un générateur compilé contre un Roslyn plus récent que celui sur lequel tourne KillMutants
reste inspectable — c'est enregistré dans `SourceGenerators.Unloadable` et signalé par son nom plutôt
que de ressortir en erreur de compilation inexpliquée. Un générateur ayant besoin d'une *version
différente* d'un assembly déjà chargé par l'hôte obtiendra celui de l'hôte : le repli `Resolving` ne
se déclenche jamais pour un assembly qui s'est résolu. Ce dernier point est **assumé** plutôt que
corrigé. Charger les analyseurs dans leur propre contexte le règlerait et exigerait de partager à la
main les assemblys Roslyn au travers de la frontière : beaucoup d'appareillage pour un cas que nous
n'avons pas encore rencontré.

**Nos tests.** `MutationTestingEndToEndTests.A_source_generator_with_a_dependency_of_its_own_is_run_and_not_mutated`,
contre `tests/fixtures/generator`, qui échoue sur chacun des deux défauts pris isolément.

---

## RB-019 — Un motif est fait de constantes, et un enregistreur n'en est pas une · COUVERT

La seule entrée de ce fichier issue de la lecture de Stryker.NET plutôt que de l'exécution de notre
propre outil — ce à quoi sert précisément la méthode annoncée en tête de document.

**Comment elle a été trouvée.** Leur liste d'orchestrateurs comporte un
`ConstantPatternSyntaxOrchestrator` dont tout le corps est « bloquer l'injection ici, la rétablir
ensuite ». Rien n'y dit pourquoi ; la question était donc de savoir si la contrainte qu'il défend
existe encore pour nous — notre instrumentation est un appel enveloppant et non un interrupteur
injecté, si bien que la plupart de leurs règles de placement ne s'appliquent pas. Celle-ci si.
Mesuré sur le SDK .NET 10 : instrumenter le littéral de `s is "abc"` donne
`CS9135 - a constant value of type 'string' is expected`, et de même pour un bras d'expression
`switch`. Le build instrumenté échoue, donc le run s'arrête avant d'avoir testé un seul mutant.

**La règle.** Aucun site ayant un ancêtre `PatternSyntax` ou `SwitchLabelSyntax` ne porte
d'enregistreur. Une clause `when` en est délibérément exclue : elle est sœur du motif et non partie
de lui, et ses expressions sont du code ordinaire. Un motif qui est lui-même un site de mutation, comme `< 0 or > 100`
pour la famille `Pattern` (DEC0018), n'en porte pas non plus : ce n'est pas une expression, et un appel
n'a rien à y envelopper.

**Ce qui demeure.** La *mutation* n'est pas affectée, et ne doit pas l'être : `s is "abc"` réécrit en
`s is ""` est une constante, compile, et change ce qui correspond. C'est une règle sur les
enregistreurs, exactement comme RB-017 — les mutants de ces sites sont testés contre la suite
complète au lieu d'un sous-ensemble mesuré.

**Nos tests.** `MutationSitesTests.A_site_inside_a_pattern_carries_no_recorder`,
`A_site_in_a_when_clause_still_carries_one`, et les entrées de corpus « a literal in a constant
pattern » et « a literal in a switch expression arm », qui vérifient les deux moitiés à la fois : les
mutants compilent et diffèrent, et instrumenter le fichier le laisse compilable.


---

## RB-020 — Une deuxième exécution dans le même processus réutilise les générateurs de la première · OUVERT

**Comment elle a été trouvée.** En écrivant le test de RB-021, par accident. Deux tests de bout en
bout dans le même processus s'exécutent sur le même projet de test à générateur : le premier y ajoute
un générateur qui lève, le second utilise le projet tel quel. Le second a échoué, de manière
déterministe, trois fois sur trois — et il a échoué parce qu'il exécutait les générateurs du
*premier*.

**Le mécanisme.** `SourceGenerators.AnalyzerLoader` charge les assemblages de générateurs d'un projet
avec `AssemblyLoadContext.Default.LoadFromAssemblyPath`. Ce contexte met en cache par *identité*
d'assemblage et non par chemin : le deuxième appel pour un `Sample.Generator.dll` situé ailleurs
renvoie l'assemblage déjà chargé depuis le premier chemin — quel que soit son contenu, et même si ce
chemin n'existe plus. La liste `Directories` que parcourt le repli `Resolving` est `static` elle
aussi, si bien que les répertoires d'analyseurs d'une exécution restent sur la liste de toutes les
suivantes.

Cela se manifeste sous deux formes, toutes deux observées. La deuxième exécution récupère les
générateurs de la première — le cas ci-dessus — ou bien elle n'en récupère aucun : sur la suite
complète, une exécution du projet de test à générateur a annoncé huit générateurs là où elle aurait
dû en avoir neuf, celui du projet n'ayant discrètement rien apporté, et la compilation a ensuite
échoué sur le code qu'il aurait dû produire. Rien n'a été consigné comme non chargeable : l'exécution
ignorait qu'il manquait quoi que ce soit.

**Ce que cela coûte.** Rien via la ligne de commande, qui exécute une session par processus puis
s'arrête. Via l'API — `MutationTesting.RunAsync` appelé deux fois, ce que font nos propres tests et
ce que ferait un mode surveillance ou une intégration dans un IDE — une deuxième exécution génère
silencieusement avec les générateurs de la première. La compilation n'est alors plus celle du projet,
et chaque verdict mesuré contre elle décrit autre chose. C'est exactement la défaillance que cet
outil existe pour ne pas produire, atteinte par un chemin que l'outil livré n'emprunte pas
aujourd'hui.

**Une deuxième conséquence, sur Windows seulement.** Un assemblage chargé dans un contexte qu'on ne
décharge jamais reste *ouvert*, et Windows refuse de supprimer un fichier ouvert. Mesuré sur un
exécuteur Windows : deux tests de bout en bout ont échoué à la fermeture avec
`UnauthorizedAccessException : Access to the path 'Sample.Generator.dll' is denied`, en supprimant le
répertoire temporaire où le projet de test avait été copié — alors que toutes leurs assertions
étaient passées. Linux et macOS suppriment le fichier sans rien dire.

Autrement dit, un appelant qui utilise KillMutants en bibliothèque dans son propre processus, sous
Windows, ne peut pas nettoyer les répertoires d'où venaient les analyseurs d'une exécution, tant que
le processus vit. C'est une fuite et non un verdict faux, ce qui ne change pas la priorité de cette
entrée — mais c'est la même cause profonde sous un autre habit, et c'est ce qui rend le correctif
ci-dessous plus urgent sous Windows qu'ailleurs.

**Pourquoi elle est ouverte plutôt que corrigée.** Le correctif est celui que RB-018 a déjà écarté :
donner aux analyseurs leur propre `AssemblyLoadContext` et partager les assemblages Roslyn à la main
par-dessus la frontière. C'est une vraie mécanique, et elle relève d'un changement à elle seule
plutôt que de la fin d'un autre. En attendant, notre propre projet de test à générateur renomme son
assemblage lorsqu'il porte un générateur délibérément cassé, pour que la collision ne puisse pas
atteindre un autre test, et `FixtureCopy.Dispose` tolère un répertoire que Windows lui refuse.

**Nos tests.** Aucun pour l'instant sur la réutilisation elle-même. C'est ce que veut dire OUVERT
ici. Le verrou Windows est toléré et non testé : un test affirmant qu'un fichier reste verrouillé
serait un test affirmant le défaut.

---

## RB-021 — Un générateur qui échoue produit un avertissement, et un avertissement n'arrête rien · COUVERT

**Comment elle a été trouvée.** Une revue automatique de la pull request d'ouverture de ce dépôt a
pointé `SourceGenerators.Run`, qui jetait les diagnostics renvoyés par
`RunGeneratorsAndUpdateCompilation`. Elle avait raison, et ce qui rend cela important, c'est la
sévérité.

**Ce qui a été mesuré.** Contre Roslyn 5.9, un générateur qui lève depuis son initialiseur est
signalé par `CS8784`, de sévérité **Avertissement** ; un générateur qui lève pendant la génération
donne `CS8785`, avertissement lui aussi. Dans les deux cas le générateur ne contribue rien et la
compilation émet quand même. C'est le bon comportement pour un compilateur — les erreurs qui suivent
désignent le vrai problème — et c'est le mauvais comportement à hériter en silence : RB-004 relâche
déjà les avertissements-en-erreurs, si bien que rien en aval ne l'aurait remarqué.

**Pourquoi ce n'est pas simplement une erreur de compilation.** Quand le code manquant est
nécessaire, l'émission échoue et l'exécution s'arrête bruyamment ; ce cas-là n'a jamais fait de
doute. Le cas dangereux est celui d'un générateur dont la sortie n'est pas ce que les tests
sélectionnés exercent : l'assemblage émet, la ligne de base passe, les mutants sont tués, et le score
décrit un assemblage que le projet ne construit pas.

**La règle.** Une exécution de générateurs emporte ses échecs avec elle. À la reconstruction de la
ligne de base, un échec est fatal — tout ce que l'exécution mesure est comparé à cette compilation.
À l'émission d'un mutant, il ne l'est pas : une mutation peut réellement casser ce qu'un générateur
lit, donc le mutant est rapporté comme n'ayant pas pu être construit, ce que le score laisse de côté
et que l'exécution rapporte comme intestable. Une erreur émise par un générateur compte aussi comme
un échec : le projet compilait avant que KillMutants n'y touche.

**Nos tests.** `SourceGeneratorFailureTests`, qui épingle les deux identifiants de diagnostic et leur
sévérité et prouve que les avertissements propres à un générateur ne sont pas traités comme des
échecs, et
`FailedGeneratorTests.A_run_stops_rather_than_reporting_on_a_compilation_a_generator_did_not_finish`,
qui ajoute un générateur qui lève et dont la sortie n'est nécessaire à personne — la compilation
fonctionne donc toujours, et seule la nouvelle règle arrête l'exécution.

---

## RB-022 — Chaque émission construit un nouveau pilote de générateurs · ACCEPTÉ

**Comment elle a été trouvée.** La même revue automatique que RB-021 a relevé que
`SourceGenerators.Run` jette le pilote renvoyé par `RunGeneratorsAndUpdateCompilation` — celui qui
porte l'état incrémental de Roslyn — si bien qu'un projet à plusieurs centaines de mutants exécute
ses générateurs à froid autant de fois, au lieu de bénéficier des exécutions ultérieures mises en
cache que la conception annonce.

**Ce qui a été mesuré.** L'observation est juste sur le mécanisme et fausse sur ce qu'il coûte.
Contre le SDK .NET 10 sur `tests/fixtures/single`, qui embarque huit générateurs sans en demander
aucun — `Microsoft.Interop.LibraryImportGenerator` et ses semblables sont livrés avec le
framework :

| | Coût |
| --- | --- |
| Première exécution des générateurs dans le processus | 1 139 ms |
| Chacune des suivantes | 4,5 ms |
| L'émission entière qui l'entoure | 9 ms |

La première exécution, c'est le chargement des assemblages et la compilation JIT. Elle est payée une
fois par processus quelle que soit la façon dont le pilote est conservé : ce n'est donc pas ce que la
réutilisation ferait gagner ; les 4,5 ms le sont. Rapporté à notre dernière exécution sur nous-mêmes
— 499 mutants en 7,4 minutes — conserver l'état du pilote récupérerait environ deux secondes, moins
d'un pour cent de l'exécution, et la phase des mutants est dominée par le lancement des hôtes de test
bien plus que par quoi que ce soit que fasse Roslyn.

**Pourquoi c'est accepté plutôt que corrigé.** Un pilote est un état, et les mutants sont testés sur
plusieurs travailleurs à la fois. Acheter moins d'un pour cent d'une exécution au prix d'un état
partagé entre ces travailleurs est un mauvais marché pour un outil dont la pire défaillance est un
verdict discrètement faux — et RB-020, sur la même page, montre ce que le partage d'état de
chargement entre exécutions nous a déjà coûté. C'est consigné plutôt que fait, pour que la prochaine
personne qui remarquera le pilote jeté trouve la mesure au lieu de la refaire.

---

## RB-023 — Un bac à sable isole l'assemblage, pas le système de fichiers que les tests touchent · OUVERT

**Comment elle a été trouvée.** En passant l'épreuve proposée par un second rapport terrain :
balayer le même projet à concurrence 1 puis à concurrence N, et exiger que les verdicts coïncident
mutant par mutant. S'ils ne coïncident pas, l'outil ne mesure pas le code, il mesure la machine.

**Ce qui a été mesuré.** Ce dépôt, 516 mutants, quatre cœurs :

| | `-p 1` | `-p 4` |
| --- | --- | --- |
| Tués | 156 | 158 |
| Survivants | 169 | 167 |
| En dépassement de délai | 0 | 0 |
| Score | 30,23 % | 30,62 % |

Deux mutants sur 516 — 0,4 % — survivent seuls et sont tués sous charge. Les deux sont dans
`MsBuildQuery`, et leurs deux tueurs appartiennent à `ProjectCompilationTests`, la seule classe de
tests qui lance un vrai MSBuild contre le répertoire de fixture partagé du dépôt. L'un des deux
inverse la garde qui force `CoreCompile` à s'exécuter : son observabilité dépend entièrement d'un
fichier de cache situé dans un répertoire où les trois autres travailleurs écrivent aussi.

**Le mécanisme.** Chaque travailleur a son bac à sable, et le bac à sable contient l'assemblage sous
test. Il ne contient rien de ce que les tests atteignent par eux-mêmes : un répertoire de fixture, un
chemin temporaire, une base, un port. Quatre travailleurs exécutent donc quatre copies d'une suite
écrite pour s'exécuter une fois, et `DisableParallelization` à l'intérieur d'un processus de test ne
dit rien de quatre processus.

**Ce que ce n'est pas.** Pas la défaillance de délai décrite par le rapport terrain — aucun mutant
n'a dépassé le délai dans l'un ou l'autre balayage, et le budget n'en a jamais approché. C'est la
même classe de défaut arrivée par un autre chemin : un verdict qui dépend d'autre chose que du code
sous test.

**Ce qui existe déjà.** `--verify-kills` rejoue seuls un échantillon des mutants rapportés tués et
consigne un désaccord sans changer le statut. C'est exactement le mécanisme qui attrape ceci, et dans
le balayage `-p 4` il a échantillonné dix des 158 tués sans tirer aucun des deux. La taille de
l'échantillon est désormais rapportée, pour que la force du contrôle soit visible plutôt que
supposée.

**Pourquoi c'est ouvert.** Isoler le système de fichiers qu'une suite de tests atteint n'est pas
quelque chose que cet outil peut faire de l'extérieur sans décider de ce que « le système de fichiers
qu'une suite atteint » veut dire — une copie du dépôt entier par travailleur en est la version
honnête, et elle est chère. Les options à peser : donner à l'échantillon une taille par défaut qui
veuille dire quelque chose plutôt que zéro, vérifier aussi les survivants et pas seulement les tués,
ou simplement écrire dans le rapport qu'une suite touchant un état partagé ne donnera pas la même
réponse à deux concurrences. Aucune n'est gratuite, et choisir entre elles est une décision, pas une
correction.

**Nos tests.** Aucun. La reproduction, ce sont deux balayages complets de ce dépôt, ce qui n'est pas
un test.

---

## RB-024 — Le serveur de compilation garde un assemblage d'analyseur au-delà de la vie de son répertoire · COUVERT

**Comment elle a été trouvée.** En refusant de dire « instable ». Le projet de test à générateur
échouait à la compilation depuis l'hôte de test environ une fois sur trois, toute la session durant,
avec un message accusant une dépendance de générateur pourtant bien présente sur le disque. Lancé à
la main, il passait à chaque fois.

**Reproduit sans aucune partie de cet outil.** `dotnet build` nu, trois commandes :

1. Compiler une copie de `tests/fixtures/generator`, dont l'assemblage d'analyseur est
   `Sample.Generator.Support`.
2. Supprimer cette copie.
3. Compiler une copie *fraîche* du même projet.

La troisième étape échoue, à tous les coups :

```
CSC : warning CS8784: Generator 'LimitsGenerator' failed to initialize ...
      Could not load file or assembly 'Sample.Generator.Support, Version=1.0.0.0' ...
      The system cannot find the path specified.
Ages.cs(8,23): error CS0103: The name 'Limits' does not exist in the current context
```

Le serveur de compilation partagé survit à la compilation qui l'a démarré et met en cache les
assemblages d'analyseurs par identité. La deuxième compilation récupère la copie de la première,
chargée depuis un répertoire qui n'existe plus. `-p:UseSharedCompilation=false` la fait réussir.

**Pourquoi cela nous concerne.** C'est le même défaut que RB-020 dans un autre processus : une
identité d'assemblage résolue depuis un chemin périmé, signalée comme un avertissement, laissant du
code généré manquant et la compilation échouer ailleurs. Le nôtre est dans
`AssemblyLoadContext.Default` ; celui-ci est dans le serveur de compilation du SDK. Ni l'un ni
l'autre ne dit ce qui s'est réellement passé.

**Ce qui a été fait.** `UseSharedCompilation` est désactivé pour le projet de test à générateur, le
seul qui construise un analyseur et le seul copié à chaque test. Ce n'est délibérément *pas* activé
dans le produit : un utilisateur compile son projet sur place, donc le chemin périmé ne se présente
pas, et couper le serveur de compilation lui coûterait du temps de compilation pour un problème
qu'il n'a pas.

**Ce que cela explique.** Chacun des échecs intermittents des tests de bout en bout à générateur
relevés pendant ce travail, y compris celui qui nous avait d'abord orientés vers RB-020. RB-020 reste
réelle et reste ouverte — elle a été mesurée séparément, dans notre propre processus — mais elle
n'était pas la cause des échecs de compilation.

## RB-025 — Le support de test n'est pas le sujet, et le conseil de xUnit aggravait le cas · COUVERT

**Comment elle a été trouvée.** Une revue du DEC0010, au cinquième passage sur la même règle. Chaque
passage précédent avait trouvé le correctif appuyé sur une donnée que le changement pouvait effacer ;
celui-ci l'a trouvé appuyé sur une classification que l'outil ne fait pas. Exécuter ensuite l'outil
sur la forme décrite a révélé pire — et la lecture qui l'avait prédit était fausse.

**Ce que disait la lecture.** Que `Tests -> TestSupport -> ProjectA` perdrait `ProjectA`, parce que la
découverte cesse de marcher sur un projet de test.

**Ce qu'a dit l'exécution.** Elle n'allait même pas jusque-là :

```text
Discovering projects - Sample.Library.Tests
Building test projects - Sample.Support
'Sample.Support' cannot be used: KillMutants could not find 'xunit.v3.core.dll' ...
```

xUnit v3 refuse d'être référencé par une bibliothèque de classes — *« xUnit.net v3 test projects must
be executable ... If this is not a test project, reference xunit.v3.extensibility.core instead »* —
si bien qu'une bibliothèque d'aide doit référencer `xunit.v3.assert` ou
`xunit.v3.extensibility.core`. Les deux commencent par `xunit.v3`, et `IsTestProject` matchait ce
préfixe. La bibliothèque était donc classée suite de tests, l'exécution a tenté de la lancer, et elle
s'est arrêtée. **Suivre l'instruction de xUnit rendait un projet impossible à mesurer.**

**Le correctif, en deux moitiés.** Un projet de test doit désormais être `Exe` — la condition même que
xUnit impose à la construction. Cela couvre toute bibliothèque de support qui référence xUnit,
c'est-à-dire la plupart, sans que l'utilisateur ait rien à déclarer.

`Exe` seul ne suffit pas, et la revue a rattrapé l'affirmation excessive avant la livraison : un
exécutable qui référence `xunit.v3.extensibility.core` n'est pas non plus un projet de test, et
l'appeler ainsi en ferait un mur dans le graphe de références plutôt qu'un trou. Mesuré sur les
paquets 4.0.0, en construisant contre chacun un exécutable doté de son propre `Main` :

| Paquet | Se construit avec son propre `Main` | `xunit.v3.core.dll` en sortie |
| --- | --- | --- |
| `xunit.v3`, `xunit.v3.core`, `xunit.v3.mtp-v2` | non — CS0017, xUnit en avait déjà fourni un | — |
| `xunit.v3.extensibility.core` | oui | **oui** |
| `xunit.v3.assert` | oui | non |

La ligne du milieu est la coupante : un tel projet passe le test du préfixe *et* la vérification
d'exécutabilité que l'outil fait après la construction, si bien que rien en aval ne l'aurait
rattrapé. Le paquet est donc désormais reconnu par son nom, parmi les quatre qui tirent
`xunit.v3.core.mtp-v2` — le paquet qui engendre le point d'entrée — et la propriété `XunitTestProject`
de xUnit lui-même est interrogée d'abord. Cette propriété est posée dans les props `buildTransitive`
de `xunit.v3.core.mtp-v2`, donc elle reconnaît des variantes dont l'outil n'a jamais entendu parler ;
elle arrive par les imports engendrés de NuGet, donc elle est vide tant que le projet n'a pas été
restauré — mesuré `true` sur un projet restauré et vide sur le même privé de son `obj` — et la
découverte s'exécute avant toute construction. Aucune des deux questions ne suffit seule.

Le reste est déclaré, parce que pour une bibliothèque ordinaire de constructeurs aucun fait
structurel ne la sépare du code sous test : `<KillMutantsTestSupport>true</KillMutantsTestSupport>`
supprime le projet comme cible sans cacher ce qui se trouve derrière — un trou dans le graphe, pas un
mur, exactement comme une exclusion.

Une seconde passe de revue a ajouté la préséance entre les deux, qui manquait : une déclaration
l'emporte sur la détection, si bien que les deux réponses ne peuvent jamais être oui ensemble. Sans
cela, la découverte atteint d'abord son test de projet de test et cesse d'y marcher : un utilitaire
déclaré qui se trouve être une application de test exécutable serait lancé comme une suite et
cacherait tout ce qu'il référence — la déclaration silencieusement ignorée, ce qu'une déclaration ne
doit jamais être.

**Ce que cela coûtait.** Mesuré sur `tests/fixtures/testsupport`, dont la bibliothèque de support
porte une comparaison à elle :

| | Mutants | Score |
| --- | --- | --- |
| Non déclarée | 4, dans deux fichiers | 25 % |
| Déclarée | 2, dans la bibliothèque sous test | 50 % |

De l'échafaudage que personne n'avait cherché à mesurer divisait par deux le score rapporté.

**Ce qui reste ouvert.** La frontière de `--since` dans le DEC0011. Une modification d'une
bibliothèque de support *déclarée* peut désormais être reconnue comme relevant du côté tests, ce dont
ce document a besoin ; une modification d'une bibliothèque non déclarée, non — pas plus qu'une
modification de configuration partagée hors d'un projet de test. La garantie énoncée là-bas est
inchangée : elle couvre les projets de test reconnus, et cette entrée réduit ce qui se trouve en
dehors plutôt qu'elle ne ferme la frontière. Cette formulation bornée est elle-même la raison d'être
de cette entrée — le document disait autrefois « jamais un faux vert » — et elle le reste.

**Nos tests.** `ProjectFactsTests` épingle la table de vérité dans les deux sens : `xunit.v3.assert`
sur une bibliothèque, un exécutable qui référence `xunit.v3.extensibility.core`, un exécutable qui ne
référence aucun cadre de test, et une variante que personne n'a nommée mais dont la propriété de
xUnit se porte garante.
`TestSupportProjectTests` exécute les trois cas de bout en bout : le code de production derrière une
bibliothèque de support est atteint, une bibliothèque de support non déclarée est mutée comme
n'importe quel projet, et une bibliothèque déclarée est ignorée sans cacher ce qu'elle référence.


## RB-026 — Un dépôt derrière un lien symbolique perd ses références de projet transitives · COUVERT

**Comment elle a été trouvée.** Le poste macOS de l'intégration continue a échoué sur trois tests de
bout en bout qui passent sous Linux et Windows, avec `CS0103: The name 'Money' does not exist in the
current context` — un projet de test compilé sans la bibliothèque qu'il est censé exercer.

**Ce que c'est.** Sous macOS, `Path.GetTempPath()` renvoie un chemin sous `/var`, qui est un lien
symbolique vers `/private/var`. MSBuild résout le lien pour les projets référencés et pas pour celui
qu'on lui a donné. Le journal de restauration écrit les deux orthographes, à deux lignes d'écart :

```text
Restored /private/var/.../Sample.Support/Sample.Support.csproj
Restored /var/.../Sample.Library.Tests/Sample.Library.Tests.csproj
```

et la référence transitive se perd entre les deux : `Tests -> Support -> Library` compile sans
`Library`.

**Ce n'est pas un défaut de macOS.** Reproduit sous Linux en plantant la même fixture derrière un lien
symbolique et en construisant à travers : erreur identique, depuis un simple `dotnet build`, sans que
KillMutants intervienne. Ce qui est à nous, c'est le harnais de bout en bout, qui donnait à MSBuild
une forme de chemin qu'aucun dépôt réel n'a.

**Le correctif.** `FixtureCopy` résout une fois pour toutes les liens du chemin vers le répertoire
temporaire, si bien que chaque fixture est construite au chemin qu'aurait le dépôt d'un utilisateur.
.NET n'a pas de `realpath` : le chemin est donc parcouru depuis la racine et chaque composant résolu
par `ResolveLinkTarget` — sous macOS, le lien est `/var`, quatre niveaux au-dessus de la feuille.

**Ce qui reste ouvert.** Un utilisateur dont le dépôt est réellement atteint par un lien symbolique
obtient le même échec de son propre `dotnet build`, avant que KillMutants n'intervienne : il n'y a
donc rien à corriger côté outil. C'est consigné parce que l'échec nomme un type manquant et non une
référence manquante, et que personne en le lisant ne soupçonnerait le chemin.


## RB-027 — Un projet de test reste un mur dans le graphe de références · OUVERT

**Comment elle a été trouvée.** Lue dans le code en corrigeant RB-025, et pas encore reproduite sur
une fixture — d'où le fait que ceci soit une affirmation sur
`ProjectDiscovery.ReachableProjectsAsync` et non une mesure.

**Ce qu'elle dit.** Le parcours s'arrête sur un projet de test :

```csharp
if (facts is null || facts.IsTestProject) { continue; }
```

Le `continue` précède la mise en file des références : rien de ce qui se trouve sous un projet de test
n'est parcouru. `Tests -> IntegrationTests -> Core` perdrait donc `Core`, à moins qu'un autre projet
de test ne l'atteigne directement.

**Pourquoi cela compte.** C'est la troisième occurrence d'un même motif, et les deux premières se sont
révélées réelles : un projet exclu était un mur — `Tests -> ExcludedFacade -> Core` perdait `Core` et
ne disait rien — et une bibliothèque de support l'était jusqu'à ce changement. La règle établie par
les deux précédentes est qu'un projet écarté comme *cible* doit malgré tout être parcouru comme
*graphe*, et voici le seul endroit où elle n'est pas appliquée. Écarter un projet de test des cibles
est juste — son code est l'étalon, pas le sujet — mais les assemblages situés sous lui sont chargés
par l'hôte de test exactement comme les autres.

**Ce que coûterait sa fermeture.** Une ligne, et une fixture où un projet de test en référence un
autre. Laissée ouverte plutôt que fondue dans le changement de RB-025 : elle a été trouvée pendant une
passe de revue, et élargir un changement en cours de revue est ce qui transforme deux passes en cinq.


## RB-028 — Une exécution annulée au premier échec est interprétée comme une exécution vide · COUVERT

**Comment elle a été trouvée.** En parcourant les survivants d'une exécution complète sur la suite
de `Reefact/slugger`, à la recherche de tests à ajouter. Deux mutants portent sur
`TokenLength.cs:31`. Le premier, `value <= 1`, a été tué par
`TokenMouldTests.Draws_one_character_at_the_position_the_source_gives`. Le second, `value >= 1`,
rejette toutes les longueurs que demande ce même test ; il a pourtant été déclaré survivant, alors
que les tests qui le couvrent sont exactement les mêmes. Appliqués à la main, trois des mutants
déclarés survivants faisaient échouer respectivement 9, 25 et 55 tests unitaires de slugger. Relancé
sur ces seuls mutants avec un seul worker, l'outil a de nouveau déclaré six survivants sur sept : un
résultat déterministe, et non une course entre workers.

**Ce qui se passe.** Les tests de chaque mutant sont lancés avec `-stopOnFail`, et xUnit 4 annule le
reste de la suite dès le premier échec. Or xUnit n'écrit les totaux d'un assemblage qu'une fois
celui-ci terminé, ce que l'annulation empêche. Le fichier de résultat contient donc :

```xml
<assembly total="0" passed="0" failed="0" errors="1" not-run="0" skipped="0" ...>
  <errors>
    <error type="assembly-cleanup" ...>
      <failure exception-type="System.OperationCanceledException"> ...
  </errors>
  <collection total="12" passed="12" failed="0" ...> ...
```

alors que les collections enregistrent toujours les tests qu'elles ont menés à terme : sur le mutant
de slugger, 176 tests répartis dans 19 collections, dont un en échec, désigné par son nom. Le runner
ne lisait ses comptes que dans les attributs de l'assemblage, et en concluait « aucun test exécuté,
une erreur ». Et la session vérifie d'abord si aucun test n'a été exécuté, avant de regarder si l'un
d'eux a échoué. Elle en déduisait que ce projet de test ne contenait aucun des tests du mutant,
passait au projet suivant, dont les tests réussissaient, et déclarait le mutant survivant.

**Pourquoi cela compte.** Le défaut inventait des lacunes dans les tests là où il n'y en avait pas,
et il frappait les mauvais mutants : plus un mutant cassait de choses, plus son premier échec
survenait tôt, et plus l'annulation risquait d'intervenir avant la fin de l'assemblage. Les mutants
les plus manifestement tués étaient donc précisément ceux qu'il déclarait survivants. Un faux
survivant de ce genre fait en outre échouer le contrôle de la pull request. Comme le phénomène
dépend du moment précis de l'annulation, il explique probablement aussi une partie des verdicts qui
changent d'une exécution à l'autre sur un même code : sur quatre exécutions de la suite de slugger
portant sur la même version de son code, 8 à 19 des 909 mutants jugés par toutes ont changé de
verdict, presque toujours entre tué et survivant.

**Le correctif, en deux volets.** Les comptes sont désormais tirés à la fois des tests que le
fichier enregistre comme exécutés et des attributs de l'assemblage, et c'est la plus grande des deux
valeurs qui est retenue : chaque source ne peut que sous-estimer le nombre réel, les attributs
lorsqu'une exécution est annulée, les éléments de test lorsqu'un fichier les omet. Un test marqué
comme non exécuté, par exemple un test explicite que personne n'a demandé, n'est compté d'aucun
côté ; sans cela, une baseline qui n'a rien exécuté serait acceptée. Par ailleurs, une exécution qui
signale une erreur n'est plus considérée comme vide, ce qui couvre le cas d'une annulation survenue
avant qu'aucune collection ne soit terminée : lorsque l'exécution d'un mutant signale une erreur, le
mutant est considéré comme tué, comme lorsqu'un test échoue. Après le correctif, les sept mêmes
mutants de slugger, relancés avec un seul worker, sont tous tués, et chacun est accompagné du nom du
test qui l'a tué.

**Nos tests.**
`XUnitTestRunnerTests.A_run_cancelled_by_its_first_failure_is_counted_from_the_tests_it_recorded`
lit un fichier de la forme mesurée, et
`A_test_the_runner_did_not_run_does_not_count_as_one_that_ran` vérifie le cas inverse.
`TestRunOutcomeTests.A_run_that_reported_an_error_did_not_run_nothing` couvre le second volet du
correctif. `CancelledRunTests.A_run_cancelled_before_it_counted_a_test_still_kills_the_mutant`
exécute la fixture en remplaçant le résultat de chaque exécution de mutant en échec par « aucun test
compté, une erreur » ; sans le correctif, les quatre mutants de la fixture sont déclarés survivants.


## RB-029 — Une constante que lit le compilateur ne peut pas être enveloppée dans un appel · COUVERT

**Comment elle a été trouvée.** Pendant la revue de #31. Une revue automatique y a montré que
`NegatedDecision` faisait un site de `Forever` dans `while (Forever)`, avec
`const bool Forever = true`, et que le build instrumenté échouait alors. La famille a appris à
laisser les constantes tranquilles, puis le même échec a été reproduit sur `main` sans aucune
nouvelle famille : `BooleanLiteral` fait déjà un site du `true` de `while (true)`.

**Ce qui se passe.** C# lit une condition constante pour décider de ce qui est atteignable et des
variables qui sont affectées. Devant `while (true)`, le compilateur conclut que la boucle ne se
termine que par un `return` ou un `break` : une méthode qui renvoie une valeur ne doit donc rien
après elle, et une variable affectée avant chaque `break` est affectée après la boucle. La sonde est
un appel, et un appel n'est jamais une constante : une fois enveloppée, la condition ne tranche plus
rien. Mesuré sur le SDK .NET 10, le build instrumenté échoue alors avec
`CS0161 - not all code paths return a value`, `CS1643` dans une lambda, ou
`CS0165 - use of unassigned local variable`, et le run s'arrête avant d'avoir testé un seul mutant.

**Pourquoi c'est important.** Une boucle dont on ne sort que par un `return`, c'est ainsi qu'on
écrit couramment une nouvelle tentative ou une lecture. Une seule méthode de ce genre, n'importe où
dans un projet, suffisait à arrêter chaque run, sur une erreur qui désignait du code que le
développeur n'a jamais écrit.

**La règle.** Un site qui est une constante, ou une partie d'une constante, ne porte pas
d'enregistreur quand le compilateur la lit. Les règles de C# sur l'atteignabilité et l'affectation
certaine lisent une constante à cinq endroits : la condition d'un branchement, d'une boucle et d'un
ternaire, la valeur qu'examine une instruction `switch`, et un opérande de `&&` ou de `||`, où
`false || int.TryParse(s, out y)` laisse `y` affecté chaque fois que l'expression est vraie. La
règle remonte d'abord à travers toutes les constantes englobantes, parce que le compilateur lit la
constante entière : `false` dans `while (!false)`, ou un littéral dans une comparaison entre deux
constantes, casse le build exactement comme `true`. Une constante que le compilateur ne lit pas
garde son enregistreur, ce qui compte, puisque c'est dans `return true;` que vit l'essentiel des
mutants de `BooleanLiteral`.

**Ce qui demeure.** Comme pour RB-017 et RB-019, c'est une règle sur les enregistreurs : les mutants
sont conservés et testés contre la suite complète. Certains ne compilent pas - `while (false)` dans
une méthode qui comptait sur `while (true)` - et coûtent chacun une compilation, rapportés en
`CompileError` et exclus du score. Ce coût est assumé plutôt qu'éliminé. Dans une méthode qui ne
renvoie rien, le même mutant compile et demande si la boucle fait quoi que ce soit qu'un test
vérifie ; distinguer les deux cas obligerait à compiler le mutant, ce que fait déjà le run.

**Nos tests.** `MutationSitesTests.A_constant_the_compiler_reads_carries_no_recorder`, son
contrepoids `A_constant_the_compiler_does_not_read_still_carries_one`, et le jeu de corpus
`ReadThroughAConstant` : onze formes, d'un `while (true)` dont on ne sort que par un `return` à une
constante opérande de `||`. Chacune cassait le build instrumenté avant la règle, et compile après.


## RB-030 — Une variable affectée derrière un court-circuit, c'est RB-016 sans la déclaration · COUVERT

**Comment elle a été trouvée.** En sondant les voisins de RB-029.
`if (s != null && int.TryParse(s, out y))`, avec `int y;` déclaré sur une ligne à part, cassait le
build instrumenté sur `main`.

**Ce qui se passe.** C'est exactement l'échec de RB-016. `y` n'est affecté que si l'opérande gauche
est vrai, puisque sinon `&&` n'évalue pas son opérande droit ; `TryParse` l'affecte même quand
l'analyse échoue. Le compilateur sait donc que `y` est affecté chaque fois que la condition entière
est vraie, et c'est tout ce dont le `return y` a besoin. Transformer le `&&` en `||`, ou nier la
condition, casse cela : `y` est lu là où il peut ne pas être affecté, `CS0165`, une erreur de
compilation. Envelopper la condition dans la sonde perd de la même façon ce que le compilateur
savait du cas vrai : le build instrumenté échoue, et le run s'arrête avant d'avoir testé un seul
mutant. La règle de RB-016 ne le voyait pas, car elle cherche une déclaration, et la condition n'en
contient aucune : la variable a été déclarée plus haut. Une affectation, `a && (y = f()) > 0`,
produit le même effet.

**Pourquoi c'est important.** `int value; if (... && int.TryParse(text, out value))`, c'est ainsi
qu'on écrivait le C# avant `out var`, et un outil de mutation est précisément pointé sur du code de
cet âge-là.

**La règle.** Une expression qui affecte une variable dans une partie que C# peut sauter n'est pas
mutée, et donc, comme pour RB-016, jamais instrumentée. Les parties qui peuvent être sautées sont
l'opérande droit de `&&`, `||` ou `??`, une branche d'un ternaire, ce qui suit un `?.`, et un bras de
`switch`. Une affectation, c'est un argument `out` ou une expression d'affectation. Une partie
toujours évaluée ne compte pas : dans `int.TryParse(s, out y) && a`, le `out` est dans l'opérande
gauche, `y` est affecté sur tous les chemins, et le `&&` reste muté. Les opérandes eux-mêmes non
plus : `s != null` reste muté à côté du `TryParse`, puisqu'aucun des deux n'affecte rien dans une
partie qu'il peut sauter.

**Ce que ça coûte.** Les mutants d'une condition qui affecte derrière un court-circuit : l'échange
de son `&&` et sa négation. Les comparaisons et les appels qu'elle contient sont conservés.

**Nos tests.** `MutationSiteTests.An_expression_that_assigns_on_some_paths_only_is_not_mutated`, qui
vérifie aussi que les opérandes voisins restent mutés, et son contrepoids
`An_expression_that_assigns_on_every_path_is_still_mutated`. Le corpus contient cinq formes : un
`out` derrière `&&` et derrière `||`, une affectation derrière `&&`, un `out` dans la condition d'un
ternaire, et un `out` lu sur tous les chemins. Les trois premières cassaient à la fois les mutants et
le build instrumenté avant la règle ; toutes compilent désormais dans les deux cas.


---

## RB-031 — Un test doté d'un nom d'affichage n'était jamais lancé contre les mutants qui le visaient · COUVERT

**Comment cela a été trouvé.** En lançant KillMutants sur `Reefact/just-dummies`. Son projet
générateur affichait 6 % de tués, et tous les mutateurs à zéro ou presque. Le premier survivant,
`"Create"` devenu `""` dans `Composition.cs`, appliqué à la main, faisait échouer deux de ses tests ;
lancé avec `--no-coverage`, 13 des 18 mutants du fichier étaient tués, contre aucun avec la couverture.
Le score mesurait le filtre, pas les tests.

**Ce qui se passe.** La passe de couverture listait les tests avec `-list tests/json`, qui imprime le
nom d'affichage de chacun, et rendait chaque nom au runner par `-method`. Un nom d'affichage n'est
`Namespace.Classe.Méthode` que par défaut. `[Fact(DisplayName = "The v1.0 pattern is Any{Type}.")]`
imprime cette phrase, `-method` attend une méthode, et une phrase ne sélectionne aucun test : mesuré
avec xUnit 4.0.2, zéro test lancé. Cette suite déclare ainsi 266 noms d'affichage. Chaque mutant que la
sélection atteignait était alors lancé contre rien, l'exécution ne voyait aucun échec, et le verdict était
`Survived` - un manque imputé à des tests que personne n'avait sollicités.

C'est la seconde moitié d'un problème déjà résolu de l'autre côté. `ReadFailures` nomme un tueur à
partir du `type` et du `method` du résultat pour la même raison, et le dit ; la liste n'avait pas reçu
le même soin. DEC0006 énonce déjà l'identité sur laquelle indexer, `Namespace.Classe.Méthode`. Le code
avait mesuré que le nom d'affichage en était une sur une fixture aux noms par défaut, et pris les deux
pour la même chose.

**Pourquoi cela compte.** L'échec est silencieux et il se trompe dans le sens qui se lit comme un
constat. Une équipe qui écrit ses tests en prose obtient un score de mutation proche de zéro, conclut
que ses tests sont faibles, et rien de ce que l'outil lui dit ne lui permet de douter de lui.

**La règle.** Deux, parce que chacune seule laisse l'échec de l'autre debout.

1. Les tests sont listés avec `-list methods/json`, qui imprime l'identité que `-method` accepte.
2. Un mutant n'est `Survived` que si un test a tourné. Quand la sélection n'a atteint aucun test dans
   aucun projet, toute la suite est lancée à la place - plus lent, jamais faux - comme l'exécution le fait
   déjà quand la couverture est inconnue. C'est la leçon de RB-028 une nouvelle fois : un verdict doit
   venir d'une exécution qui a jugé quelque chose. Quand même la suite complète ne lance rien, il n'y
   a aucun verdict à consigner : la ligne de base a prouvé que la suite non mutée lance des tests, pas
   que le mutant en produit encore. L'exécution s'arrête et nomme le mutant, comme un environnement
   cassé et non comme un survivant.

**Ce que cela coûte.** Une exécution supplémentaire de la suite complète pour un mutant dont la sélection n'a rien
trouvé, ce qui, après la première règle, est une liste en désaccord avec le filtre et non un cas
normal. La sélection reste par méthode, comme DEC0006 le dit déjà : les cas d'une théorie tournent
toujours ensemble.

**Nos tests.** `DisplayNamedTestsTests` : sélectionner par couverture donne les verdicts de
l'exécution de la suite complète sur une suite dont tous les tests portent une phrase pour nom (il échoue sans le
changement de liste), un tueur est toujours nommé par sa méthode, et, sur un runner dont la liste
rend des phrases, le repli permet de détecter les mutants que la suite élimine (il échoue sans
le repli).

---

## RB-032 — Un bac à sable dans le répertoire temporaire perd les ancêtres que ses tests remontent · COUVERT

**Comment il a été trouvé.** En lançant KillMutants sur `Reefact/first-class-errors` à `8f84258`
(#44). La baseline de `FirstClassErrors.RequestBinder.UnitTests` a échoué au bout de 35 minutes de
run, sur deux tests sur 152, alors que la suite passait sous `dotnet test` trois fois de suite.

**Ce qui se passe.** Les deux tests, dans `AnalyzerDogfoodingTests`, trouvent le projet qu'ils
vérifient en remontant depuis `AppContext.BaseDirectory` jusqu'à un répertoire qui contient
`FirstClassErrors.RequestBinder/FirstClassErrors.RequestBinder.csproj`. Le commentaire du projet dit
pourquoi il n'utilise pas `[CallerFilePath]` : un build CI déterministe réécrit ce chemin en `/_/…`.
Le bac à sable copiait la sortie des tests dans un répertoire sous `Path.GetTempPath()`, dont aucun
ancêtre ne contient le dépôt ; la remontée ne trouvait rien et les deux tests levaient une
exception. Copier le répertoire de sortie dans `/tmp` et y lancer l'application de test le reproduit
sans KillMutants.

**Pourquoi c'est important.** Remonter depuis l'assembly de test est une manière courante d'atteindre
un fichier de projet, une solution, un `.git` ou un répertoire de fixtures, et c'est celle qui
résiste à un build déterministe. Une suite écrite ainsi ne pouvait pas être mesurée du tout, et
l'arrêt arrivait tard : tous les projets précédents avaient été jugés, et le rapport était perdu avec
le run.

**La règle.** Les copies de bac à sable de chaque projet de test sont créées à côté de sa propre
sortie de build, dans un répertoire `killmutants` voisin de `bin/<configuration>/<framework>`, plutôt
que dans le répertoire temporaire. La copie a alors les ancêtres de l'original. Chaque projet de
test, et non chaque cible : une cible peut contenir plusieurs suites dans des répertoires différents,
et la première version de cette règle les plaçait toutes à côté de la sortie de la première suite, où
la seconde perdait ses propres ancêtres - relevé en revue de #58. C'est le seul endroit
où un projet écrit déjà et que tout dépôt ignore déjà : l'arbre de travail reste aussi propre que le
build l'a laissé, ce qu'exige une série reprise (DEC0015). Les répertoires sont supprimés après la
cible, et chaque `killmutants` aussi lorsqu'il ne contient plus rien.

**Ce que ce n'est pas.** RB-023 est l'autre face du même choix : un bac à sable isole l'assembly mais
pas le système de fichiers que les tests atteignent, si bien que des workers concurrents peuvent
toujours se croiser dans un répertoire de fixtures partagé. Déplacer le bac à sable n'y change rien.

**Ce que cela coûte.** Un run interrompu laisse désormais son bac à sable sous `bin` plutôt que dans
le répertoire temporaire (RB-006) ; supprimer la sortie de build l'efface.

**Nos tests.** `SandboxParentTests` : le parent se trouve à côté de la sortie de build propre à un
projet de test, pour la disposition classique comme pour la disposition `artifacts`, et avec deux
suites dans des répertoires distincts chaque copie garde sa propre suite parmi ses ancêtres et pas
l'autre (il échoue quand toutes les copies vont à côté de la sortie de la première suite). Vérifié sur le cas réel : avec seulement
`RequestBinder.UnitTests` sélectionné, la baseline passe, les bacs à sable apparaissent sous
`bin/Release/killmutants`, et rien ne reste ensuite.

---

## RB-033 — Un argument de capacité produit un mutant que son appelant ne peut pas tuer · OUVERT

**Comment il a été trouvé.** En lançant KillMutants `13b0229` sur `Reefact/enum-member-name-binding`
à `bc6eda9`, à côté de Stryker.NET 5.0.0 sur le même commit (#76). Sur les 26 survivants, cinq se
lisaient comme équivalents, et celui-ci figurait dans les deux rapports :
`EnumMemberNameSchemaTransformer.cs:233`, `StringBuilder escaped = new(name.Length * 4);`, où
`Arithmetic` a produit `name.Length / 4`. La capacité du builder change le moment où il grandit,
jamais ce qu'il contient, et cet appelant ne lit que ce qu'il contient : aucun test de cet appelant
ne peut tuer le mutant.

**Une règle a été tentée, et retirée en revue (#81).** La première version de cette entrée faisait
de tout nœud sous un argument lié à un paramètre nommé `capacity` d'un type sous `System` un
non-site, comme une constante. La revue a trouvé quatre raisons pour lesquelles elle ne tient pas,
chacune un vrai mutant que la règle aurait perdu :

- Une capacité est observable à travers l'API qui la reçoit : `new StringBuilder(n * 4).Capacity` et
  `new List<int>(n + 1).Capacity` exposent la valeur, et une capacité mutée en négatif change si le
  constructeur lève `ArgumentOutOfRangeException`. Le survivant mesuré est équivalent *dans son
  appelant* ; le constructeur n'est pas équivalent dans tout appelant, et une règle syntaxique ne
  peut pas distinguer les deux.
- Le nom ne signifie pas allocation partout sous `System` :
  `Channel.CreateBounded<T>(capacity: n * 2)` décide combien d'écritures réussissent avant que le
  canal bloque, ce que les tests observent.
- Le sous-arbre de l'argument peut avoir des effets propres : dans `new List<int>(++n); return n;`,
  le mutant de l'incrément change ce qui est retourné, quoi que la liste fasse de la valeur.
- Un espace de noms n'est pas une propriété : du code utilisateur peut déclarer
  `namespace System.Custom`, et un paramètre `capacity` qui s'y trouve est une valeur métier que la
  règle aurait fait taire.

**Où on en est.** Un faux trou de cette forme est une affirmation sur un appelant, ce que
`--ignore-calls` permet déjà à un projet de faire (DEC0026) : nommer le constructeur fait taire les
mutants de ses arguments et les rapporte comme `Ignored`, hors du score et comptés. Aucune règle de
catalogue ne remplace cela tant qu'une règle ne voit pas ce que l'appelant fait de l'objet, ce
qu'aucune ne fait ici.

**Les quatre autres lus comme équivalents sur ce projet** — un `inherit: false` sur un attribut
qu'un enum ne peut pas hériter, une borne de boucle à `char.MaxValue` où U+FFFF n'a pas d'autre
casse, un `Remove` dont l'appelant ne relit jamais l'effet, un `Length > 0` là où le constructeur a
un argument — sont équivalents eux aussi pour des raisons que la syntaxe seule ne voit pas, et
relèvent de la même réponse.

**Nos tests.** Aucun : rien n'est couvert. L'entrée consigne la mesure et pourquoi la règle évidente
est fausse, pour que la prochaine tentative parte des quatre cas ci-dessus.

---

## RB-034 — Un `??` dont la gauche exécute du code n'avait aucun mutant demandant si elle est jamais non nulle · COUVERT

**Comment il a été trouvé.** En lançant KillMutants `13b0229` sur `Reefact/enum-member-name-binding`
à `bc6eda9`, à côté de Stryker.NET 5.0.0 sur le même commit (#77). Sur les 35 mutants que Stryker a
laissés non détectés, c'était le seul vrai trou que KillMutants n'atteignait pas : tout autre
survivant propre à Stryker a été soit tué par la suite complète une fois appliqué à la main — cinq
d'entre eux, dans du code mis en cache statique que la couverture par test de Stryker juge mal —
soit lu comme équivalent.

**Ce qui se passe.** `EnumMemberNames.cs:85` s'écrit `Nullable.GetUnderlyingType(enumType) ?? enumType`.
Le « remove left » de Stryker en a fait `enumType`, et le mutant a survécu ; appliqué à la main, les
972 tests passent. Aucun test n'appelle la méthode avec un enum nullable, donc la branche qui le
déballe n'est pas vérifiée. `NullCoalescing` avait deux mutants pour un `??` et aucun ne pouvait le
dire : le repli retiré, `Nullable.GetUnderlyingType(enumType)`, est tué parce qu'un enum ordinaire
le rend `null` et que la ligne suivante lève ; l'échange est refusé parce que la gauche est un
appel, et que `b ?? a` le sauterait dès que `b` est défini (#17). Ne garder que `b`, comme le fait
Stryker, n'était délibérément pas produit non plus : cela jette l'opérande de gauche et avec lui
tout effet de bord, transformant un signal de couverture en un changement de comportement sans
rapport.

**La règle.** La question est posée sans retirer l'appel, à la manière que DEC0017 a arrêtée pour un
ternaire — forcé, toujours évalué : `a ?? b` devient `(a is null ? b : b)`. `a` s'exécute encore,
donc un effet de bord qu'il porte continue de se produire (RB-015) ; le résultat est toujours `b`,
donc le mutant survit exactement quand aucun test n'atteint le site avec une gauche non nulle en le
remarquant. Il n'est produit que là où l'échange ne l'est pas : pour une gauche qui se limite à
lire, les deux posent la même question et seraient jugés deux fois. Les refus sont ceux de
l'échange — rien d'un côté ou de l'autre, un `throw` à droite, qui n'a pas de type à donner aux deux
branches, la même expression des deux côtés — et la forme forcée doit se convertir vers ce que
l'original représentait, comme l'échange le doit (RB-011) : `count ?? 0` vers un `int`, dont le
retrait ne compile pas, a désormais le repli forcé pour seul mutant. Entre parenthèses, parce que
`??` lie plus fort que `?:` et que l'original peut se trouver à droite d'un autre `??` ou dans la
condition d'un ternaire. Pas produit dans un arbre d'expression, qui n'accepte aucun motif
(CS8122) : la liaison spéculative ne le voit pas, et le mutant n'aurait jamais pu être rapporté
autrement que comme une erreur de compilation — relevé en revue de #81, et la même frontière à
laquelle `Pattern` s'arrête déjà.

**Pourquoi pas de record.** L'échange (#17, `be39346`) est entré dans la famille sans record, et
cette variante applique un principe accepté à un opérateur frère plutôt que de choisir entre des
réponses ; le mainteneur peut tout de même en vouloir un, puisqu'elle change ce que le catalogue par
défaut produit.

**Nos tests.** `NullCoalescingMutatorTests.A_left_that_runs_code_is_forced_to_its_fallback_and_still_evaluated`
est la ligne ci-dessus ; `A_property_whose_getter_runs_code_is_not_swapped`,
`A_left_operand_that_does_more_than_read_is_not_swapped` et
`A_fallback_that_cannot_be_null_is_not_swapped` vérifient désormais le repli forcé à côté du retrait ;
`A_fallback_that_removes_nullability_is_not_dropped` le vérifie seul ; `A_throw_fallback_is_not_forced`
et `The_fallback_is_dropped_and_the_operands_are_swapped` tiennent les refus et la précédence de
l'échange ; `The_forced_fallback_is_a_parenthesised_conditional_on_the_left_being_null` est la
vérification RB-001. `CatalogueCorpusTests` compile les deux formes et constate que chacune émet
différemment.

---

## RB-035 — Un projet signé par nom fort ne pouvait pas être recompilé, donc n'était jamais mesuré · COUVERT

**Comment il a été trouvé.** En mesurant la famille `Linq` sur `jbogard/MediatR` à `62010ba`, dans
une copie de travail dont le seul changement faisait passer `xunit.v3` de 3.2.2 à 4.0.2 (#82). Ses
suites passent, 270 et 107 tests, et pourtant l'exécution a mis `MediatR` de côté dès la baseline et
n'a rien mesuré :

```text
error CS7027: Error signing output with public key from file '../../MediatR.snk' -- Assembly signing not supported.
```

**Ce qui se passe.** La ligne de commande d'un projet signé par nom fort porte `/keyfile:`, et la
compilation reconstruite à partir d'elle sait avec quelle clé signer, mais signer demande aussi un
fournisseur pour lire la clé, et les options analysées depuis une ligne de commande n'en ont pas ;
`csc` fournit le sien, et c'est pourquoi le même projet se construit. Chaque émission d'un tel projet
échouait : la baseline, et donc chaque mutant. La signature par nom fort est courante parmi les
bibliothèques publiques — MediatR signe ses paquets comme ses tests — si bien que chacun de ces
projets était hors de portée en entier.

**La règle.** La compilation reçoit le fournisseur qu'utiliserait `csc`, qui lit la clé depuis les
chemins de recherche de la ligne de commande elle-même, de sorte qu'un fichier de clé nommé
relativement au projet se résout comme pour le build. Signé, le mutant garde l'identité contre
laquelle l'assembly de test a été compilée, plutôt qu'une assembly non signée du même nom qui en
tiendrait lieu.

**Et la clé est une entrée.** Lue à chaque émission, elle a sa place avec le source parmi ce que la
compilation consomme, et la revue de #86 a trouvé les deux endroits qui l'ignoraient. Une série à
qui l'on dit d'ignorer un `*.snk` non suivi ne refuse qu'un fichier ignoré que la compilation lit
(DEC0025), et la clé n'en faisait pas partie. Et une exécution partielle attribue un fichier modifié
au projet qui le consomme, à partir des items du projet ; la clé est une propriété,
`AssemblyOriginatorKeyFile`, et celle de MediatR se trouve deux répertoires au-dessus du projet, si
bien qu'un diff ne portant qu'une nouvelle clé n'était attribué à rien — comme l'a été autrefois un
générateur hors de tout projet. La compilation liste désormais la clé qu'elle résout, et les entrées
du projet l'incluent dès que `SignAssembly` est positionné.

**Vérifié sur le cas réel.** Avec le fournisseur, l'exécution sur MediatR passe sa baseline et
mesure 715 mutants en 17 minutes ; sans lui, elle s'arrête à la baseline comme ci-dessus. Une sonde
hors de l'outil a montré la même séparation : les options analysées seules échouent avec CS7027, et
avec le fournisseur la même compilation s'émet.

**Nos tests.** `StrongNameSigningTests.A_project_signed_with_a_key_file_above_it_emits_a_signed_assembly`,
sur la forme de MediatR — un fichier de clé deux répertoires au-dessus du projet, nommé relativement à
lui — vérifie que la baseline s'émet et porte une clé publique. Il échoue avec CS7027 sans le
fournisseur. `The_key_file_above_the_project_is_an_input_of_the_compilation` tient la première
moitié de la règle des entrées, et `AnalyzerInputTests.The_key_a_project_signs_with_is_one_of_its_inputs`
la seconde, depuis les deux requêtes qui lisent les entrées d'un projet, pour un projet qui signe et
un qui ne signe pas.

---

## RB-036 — Un projet dont `obj` n'est pas à côté de lui ne peut pas voir sa ligne de commande de compilation lue · OUVERT

**Comment il a été trouvé.** En lisant les notes de la version 5.2.0 de Stryker.NET pour ce qu'elles
disent du terrain. Son `fix(analysis): incorrect SolutionDir property` (#4043, qui ferme #4032)
répare un projet dont le `Directory.Build.props` construit `BaseIntermediateOutputPath` à partir de
`$(SolutionDir)` : Stryker cherchait les assemblies de référence sous le dossier du projet au lieu de
celui de la solution. La question était de savoir si cette forme atteint cet outil, et c'est le cas -
pas à travers `SolutionDir`, et pas de la façon dont Stryker échoue.

**Ce qui se passe.** Reproduit à `44ca3be`, sur une copie du dépôt compilée pour `net10.0`
uniquement (le `global.json` d'ici demande le SDK 11, absent de la machine) et exécutée sur une copie
de `tests/fixtures/single`, qui mesure 29 mutants en l'état. Avec les propriétés ci-dessous dans le
`Directory.Build.props`, l'exécution met `Sample.Library` de côté et ne mesure rien, code de sortie 2 :

```text
Set aside - Sample.Library (could not be analysed)
  MSBuild reported an empty compiler command line. The project may not have been built.
```

| Le `Directory.Build.props` fixe                                        | Résultat        |
| ---                                                                    | ---             |
| rien                                                                   | 29 mutants      |
| `BaseOutputPath` à côté de la solution                                 | 29 mutants      |
| `BaseIntermediateOutputPath` à côté de la solution                     | mis de côté     |
| `BaseIntermediateOutputPath` depuis `$(SolutionDir)` (le #4032 de Stryker) | mis de côté |
| `UseArtifactsOutput` = `true`                                          | mis de côté     |

`SolutionDir` est donc accessoire : `$(MSBuildThisFileDirectory)` échoue de la même façon. Ce qui
échoue, c'est de déplacer `obj`, par quelque voie que ce soit - et `UseArtifactsOutput` est
l'interrupteur propre au SDK pour cela, rien d'exotique.

**Pourquoi.** `MsBuildQuery.ForceCompileToRun` force MSBuild à relancer `CoreCompile` en supprimant
le `*.CoreCompileInputs.cache` que lit son contrôle d'incrémentalité (RB-012), et le cherche dans
`<projet>/obj`, écrit en dur. Avec `obj` ailleurs, le cache n'est jamais trouvé, la requête s'exécute
après une vraie compilation, MSBuild juge le projet à jour, saute `CoreCompile` et ne publie aucune
ligne de commande. Confirmé plutôt que supposé : sur une copie jetable du code, supprimer aussi les
caches sous l'`obj` déplacé fait mesurer à ce même projet ses 29 mutants.

**Ce que `SolutionDir` change, pour mémoire.** MSBuild le laisse indéfini pour un projet compilé seul
(`-getProperty:SolutionDir` répond `*Undefined*`), ce qui est la façon dont chaque requête d'ici
compile ; un chemin construit à partir de lui tombe donc sous le projet là où la compilation de
solution de l'utilisateur le met à la racine. Les deux arborescences sont cohérentes avec
elles-mêmes et l'exécution n'a pas besoin qu'elles concordent, mais un outil qui lirait l'`obj` de
l'utilisateur plutôt que le sien se tromperait comme le #4032. Celui-ci ne le fait pas.

**Ce qu'il faudrait pour le fermer.** Demander à MSBuild où se trouve le répertoire intermédiaire,
avec le `-getProperty` que les autres requêtes utilisent déjà, et y supprimer le cache. C'est lire la
propriété, non la rediriger, ce qui n'encourt pas l'objection de RB-012 à un `IntermediateOutputPath`
global. Savoir si c'est `IntermediateOutputPath` ou `BaseIntermediateOutputPath` qu'il faut lire - le
premier porte la configuration et le framework, le second la racine - n'est pas tranché ici, pas plus
que de savoir si un projet multi-cibles demande une réponse par framework.

**Nos tests.** Aucun pour l'instant. Le test qui échoue est la dernière ligne du tableau : une
fixture à côté de `tests/fixtures/single` dont le `Directory.Build.props` fixe `UseArtifactsOutput`,
exécutée de bout en bout, qui doit mesurer au lieu de mettre de côté. Une fixture qui déplace `obj`
par `BaseIntermediateOutputPath` est le second cas, car les deux ne suivent pas le même chemin dans
MSBuild.
