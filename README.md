# Aim Trainer

Entraînement à la visée en local (Godot 4.7 .NET, C#), réglé pour reproduire les sensations d'un FPS tactique :
sensibilité identique au jeu, FOV 103°, déplacements avec contre-strafe, spray et imprécision en mouvement.

## Lancer

```powershell
.\lancer.ps1            # compile et lance le jeu
.\lancer.ps1 -Editeur   # ouvre le projet dans l'éditeur Godot
```

Version prête à jouer (sans rien installer) : onglet **Releases** du dépôt GitHub, fichier `AimTrainer-windows.zip`.

Pour refaire ce zip après des changements (modèles d'export Godot 4.7.2 .NET installés) :

```powershell
godot --headless --path . --export-release "Windows Desktop" build/AimTrainer/AimTrainer.exe
```

Le préréglage `export_presets.cfg` laisse de côté les sons et musiques perso, les outils et le plan de map.

## Touches

| Touche (AZERTY) | Action |
|---|---|
| Z Q S D | Se déplacer |
| Shift | Marcher |
| Ctrl | S'accroupir |
| Espace | Sauter |
| Clic gauche | Tirer (maintenir = spray) |
| Clic droit | Zoom (sniper : 2 niveaux) |
| B | Menu des armes (clic sur une carte pour l'équiper) |
| 1 / 2 / molette | Arme principale / secondaire |
| Retour arrière | Relancer une partie |
| Entrée | Rejouer (écran de fin) |
| Échap | Menu des réglages (le jeu est en pause) |

## Armes

20 armes réparties en 6 catégories (pistolets, mitraillettes, pompes, fusils, snipers, lourdes).
Un pistolet va dans l'emplacement secondaire (touche 2), toutes les autres armes dans le principal (touche 1).
Le menu **B** affiche chaque arme avec son mode de tir, sa cadence et son temps de sortie.

- Temps de sortie : valeurs du tableau de référence.
- Cadence, imprécision et recul : approximations, à ajuster si besoin.
- Pompes : plusieurs plombs par tir.
- Armes lourdes : la cadence monte pendant le spray.
- Snipers : imprécis sans zoom, détruisent une boule en une balle.

Les stats sont dans `scripts/Weapons.cs`. Les sons sont générés par le code (`scripts/Sfx.cs`), sans fichier audio.
La marche (Shift) et l'accroupi sont silencieux, la course fait du bruit.

**Série de kills** : chaque kill sans rater joue le son suivant (1 → 5), le son 5 se répète ensuite,
et un tir raté revient au son 1. Pour utiliser tes propres sons, dépose `kill1` à `kill5`
(.mp3, .ogg ou .wav) dans le dossier `sons/` (voir `sons/LISEZMOI.txt`).

## Modes

- **Flick** : une boule à la fois, à toi de la détruire le plus vite possible.
- **Multi** : plusieurs boules fixes en même temps.
- **Mobile** : les boules font des allers-retours gauche/droite (mettre plusieurs "balles pour détruire" = tracking).
- **Mur de spray** : un panneau blanc à 10 m avec un point rouge. Vise le point, spray, et regarde les impacts.
- **Mur tête (immobile)** : tu ne peux pas bouger, tu es face à un mur. Les boules font des allers-retours
  à hauteur de tête (1,6 m par défaut, une ligne bleue la montre). Chaque balle ratée laisse un point rouge sur le mur.
  Distance du mur, hauteur de tête, nombre et vitesse des boules : menu Échap, section Cibles.

## Menu principal

Au lancement, le menu propose 3 grands modes et leurs sous-modes (record affiché sur chaque carte) :

| Mode | Sous-modes |
|---|---|
| **Flick** | Précision (petites boules, loin), Vitesse (3 boules proches, grand angle), Grille (9 emplacements fixes en 3×3, toujours 3 boules allumées) |
| **Click** | Ligne de tête (mur, immobile), Micro-ajustements (boules près du viseur), Réflexes (boules qui disparaissent en 0,9 s) |
| **Situations** (sans chrono) | Aléatoire, Face, Angle gauche, Angle droit, En hauteur, Hauteur en biais, Longue distance, Proche : des silhouettes traversent une ouverture entre 2 murs, vitesse Marche / Course / Mélange, déplacement libre |
| **Tracking** | Strafe (10 balles), Strafe rapide (15 balles), Multi-cibles (3 boules de 6 balles) |

La durée (30 / 60 / 90 / 120 s) se choisit en haut du menu. On revient au menu avec Échap → « Menu principal »
ou depuis l'écran de fin. Les sous-modes se règlent dans `scripts/Scenarios.cs`.

Un clic sur un sous-mode ouvre sa page : ses paramètres (taille et nombre de boules, distance, durée…),
le record, le nombre de parties, la moyenne des 10 dernières, la courbe de progression (chaque partie,
moyenne sur 5 parties, ligne du record) et la liste des dernières parties. Entrée = jouer, Échap = retour.

Munitions illimitées dans tous les modes : pas de chargeur ni de rechargement.

Quand la fenêtre passe en arrière-plan (alt-tab, réduite), le jeu se met en pause (menu ouvert en partie)
et tout le son est coupé ; la musique reprend au même endroit au retour.

## Combat (20 bots)

Map tirée du plan dessiné `maps/taupe.png` (site de gauche) : tu pars du couloir d'attaque, tu traverses
la salle d'attaque puis le passage vers le site. Les murs, caisses et le sol du site sont générés à partir
des pixels du plan par `tools/gen_map.py` (noir = mur, trait blanc = mur fin, petit carré blanc = caisse,
olive = site). Pour modifier la map : retoucher l'image puis lancer `python tools/gen_map.py`.
Les bots sont toujours tournés vers toi.

- 20 bots placés au hasard parmi 30 cachettes (coins, derrière les caisses), jamais en vue de ton apparition.
- Ils te voient (ligne de vue + champ de vision d'environ 145°), réagissent après un délai, puis ripostent.
  Tu as 100 PV : 40 par balle au corps, 160 à la tête.
- **Intelligence des bots** (scripts/BotBrain.cs) :
  - au départ ils tiennent l'angle vers l'entrée ; un bot pris de dos met un peu plus de temps à réagir,
    un bot qui pré-visait déjà l'endroit d'où tu sors réagit plus vite ;
  - **ouïe** : ils entendent tes tirs et tes pas quand tu cours (marcher en Shift ou accroupi reste silencieux) ;
  - **mémoire** : ils pré-visent la dernière position où ils t'ont vu ou entendu, pendant 8 s ;
  - **équipe** : le bot qui te voit prévient les autres ; en mobile, 1 ou 2 bots viennent se placer sous
    un autre angle pour te prendre en crossfire ;
  - **déplacements réfléchis** (mobile) : ils trouvent leur chemin sur la map (grille de navigation et A*),
    contournent murs et caisses, changent parfois d'angle après un duel, vont voir un bruit en marchant
    et font des fake peeks (une épaule qui sort puis se remet à l'abri).
- Les bots meurent en 1 balle dans la tête ou 4 dans le corps.
- Ils tiennent une arme à deux mains (modèle volontairement simple : arme, mains, bras).
- **Tu entends leurs pas quand ils courent**, en 3D (direction et distance), avec les mêmes règles que toi :
  un bot qui marche ou qui est à l'arrêt ne fait pas de bruit.
- **Précision comme toi** : un bot qui se déplace (plus vite que la vitesse de tir précis) tire presque
  toujours à côté et jamais à la tête ; il n'est précis qu'à l'arrêt.
  Mesuré : environ 2 % de touches en courant, plus de 90 % sur un arrêt net à courte distance.
- **Bots immobiles** ou **Bots mobiles**. En mobile :
  - au repos, ils se décalent de leur angle en marchant ou en courant ;
  - quand tu les regardes vraiment en face, ils font des A-D en courant, avec des arrêts nets
    (parfois accroupis). À l'arrêt ils sont très précis et visent la tête ; en courant ils arrosent
    (presque jamais touché, jamais la tête) ; l'interrupteur « Bots accroupis » de la page Combat (ou Échap → Bots)
    retire l'accroupi ;
  - quand tu t'approches d'un bot caché (moins de 10 m), il a 35 % de chances de te rusher :
    il avance vers toi en se décalant en travers de ton viseur, puis fait des A-D une fois à 3 m.
- Victoire quand les 20 sont morts (bonus de score si tu vas vite), défaite si tu meurs.
- Les sons de série de kills ne repartent pas au son 1 quand tu rates : la série continue toute la manche.
- Difficulté **Facile / Normal / Difficile** (page Combat ou Échap → Bots). Elle multiplie les réglages des bots :
  Facile = réaction ×1,6, précision ×0,6, headshot ×0,4, cadence ×0,7, 20 % de rush ;
  Difficile = réaction ×0,6, précision ×1,4, headshot ×1,8, cadence ×1,25, 50 % de rush.
  Elle règle aussi leur intelligence :

  | | Facile | Normal | Difficile |
  |---|---|---|---|
  | Entendent tes pas | 12 m | 20 m | 28 m |
  | Entendent tes tirs | 25 m | 40 m | 60 m |
  | Se préviennent entre eux | non | oui | oui |
  | Bots envoyés en crossfire | 0 | 1 | 2 |
  | Changent d'angle après un duel | 20 % | 50 % | 70 % |
  | Fake peeks | rares | parfois | souvent |
  | Vont voir un bruit | jamais | parfois | souvent |
  Chaque difficulté a ses propres records et sa courbe (Normal garde les anciens).
- Réglages dans Échap → Bots : temps de réaction, précision, chance de headshot, cadence.

## Parties chronométrées

Chaque mode se joue en partie chronométrée (60 s par défaut, réglable dans Cibles → « Durée d'une partie », 0 = mode libre) :

1. Compte à rebours 3-2-1 (musique `chargement`), pas de tir ni de boules pendant ce temps.
2. Partie : le temps restant et le score s'affichent en haut.
3. Écran de fin : score, record du mode, précision, boules/min, temps moyen par boule.
   À droite, la carte de tes tirs : la boule au centre et chaque impact avec une traîne qui montre d'où venait
   ton viseur. Orange = trop loin (tu as dépassé), bleu = trop près (pas assez), avec le pourcentage des deux.
   « Aligner les flicks » tourne tous les tirs comme s'ils venaient de la gauche.
   Musique `stats1`, ou `stats2` si tu bats ton record.
   Entrée = rejouer, Échap = réglages, F1 à F5 = autre mode.

Score = boules détruites × 100 × (0,5 + 0,5 × précision). Les records sont gardés par mode et par durée
(`%APPDATA%\Godot\app_userdata\Aim Trainer\records.cfg`). Chaque partie terminée est aussi gardée
dans `history.cfg` (300 dernières par mode) pour la courbe de progression.

## Musique

Les fichiers sont dans `musique/` : `chargement.mp3` (compte à rebours), `menu.mp3` (menus Échap et B, en boucle),
`stats1.mp3` / `stats2.mp3` (écran de fin). Remplace un fichier en gardant son nom pour changer de musique.
Volume dans Échap → Son.

**F1 à F5** changent de mode directement (Flick, Multi, Mobile, Mur de spray, Mur tête) et remettent les stats à zéro.

**Traçantes** : chaque balle laisse un trait fin du canon jusqu'à l'impact (activable et durée réglable, section Arme).

## Réglages

Tout se règle dans le menu (Échap) et est sauvegardé automatiquement
(`%APPDATA%\Godot\app_userdata\Aim Trainer\settings.cfg`).

- **Sensibilité** : même formule que le jeu (sensi × 0,07° par count). Le menu affiche l'eDPI et les cm/360°.
- **Déplacement** : vitesses, accélération, décélération et contre-strafe en m/s et m/s².
- **Arme** : arme équipée, multiplicateurs d'imprécision et de recul,
  part du recul visible à la caméra, sensi en zoom, affichage de l'arme et des impacts.
- **Son** : volume général, des tirs et des hits, son de hit, bruits de pas.
- **Cibles** : taille, nombre, points de vie, durée de vie, distance, angle, hauteur, vitesse, durée de session.

## Fusil laser (tracking)

Dans les modes de tracking (Strafe, Strafe rapide, Multi-cibles, et le tracking de « Trouver ma sensi »),
l'arme est remplacée par un **fusil laser** (scripts/WeaponLaser.cs) :

- un rayon continu tant que le clic est tenu, qui part exactement du centre de l'écran :
  pas de recul, pas d'imprécision, pas de cadence de tir ; seule compte la qualité du suivi ;
- 64 mesures par seconde : la précision affichée est la **part du temps passée sur la cible** ;
- 0,1 s de laser = 1 point de vie de la boule (Strafe : 1 s, Strafe rapide : 1,5 s, Multi-cibles : 0,6 s) ;
- le rayon devient jaune quand il est sur la boule.

## Trouver ma sensi

Bouton **Trouver ma sensi** en bas du menu principal (scripts/SensiFinder.cs et SensiScreen.cs).

- Des tests d'environ 30 s : 20 s de flicks (une boule à la fois, de 8 à 18 m, sur 110° : petits et grands flicks)
  puis 10 s de tracking (boule mobile de 8 balles).
- Chaque test utilise ta sensi multipliée, **sans l'afficher** (le HUD montre seulement « Test 3 / 9 »).
- **Recherche adaptative** : gros écarts au début (÷1,35, ×1 et ×1,35 dans le désordre). Ensuite :
  - si la meilleure est au bord (la plus basse ou la plus haute testée), on va plus loin dans ce sens
    (jusqu'à ×0,4 ou ×2,5) : le test s'adapte à un joueur dont la sensi est très loin de la bonne ;
  - sinon on resserre autour d'elle (écart ±16 %, puis ±8 %, puis ±4 %) et on s'arrête vers ±2 %.
  - En général 9 tests (environ 5 min), 13 au plus.
- Résultat lissé : une courbe passe par les notes proches de la meilleure ; son sommet donne la sensi, ce qui
  limite l'effet d'une manche ratée par hasard. En simulation (joueur dont la bonne sensi va de ×0,55 à ×2),
  l'erreur est d'environ 1 % (4 % au pire) avec 8 % de variation aléatoire d'une manche à l'autre.
- Ce qui est mesuré :
  - flicks : boules par minute, précision, temps moyen pour atteindre et détruire une boule (acquisition),
    et part des flicks qui vont trop loin (overflick) ou s'arrêtent trop tôt (underflick) ;
  - tracking au fusil laser : part du temps passée sur la cible.
- Note de chaque sensi : 70 % flick (boules par minute × précision), 30 % temps sur cible en tracking,
  par rapport à la meilleure testée.
- La tendance des flicks de la meilleure sensi la corrige de 5 % au plus : trop loin souvent = un peu plus bas,
  trop tôt souvent = un peu plus haut.
- Écran de résultat : sensi et eDPI conseillés, tableau de toutes les sensis testées, boutons **Appliquer**,
  **Garder ma sensi** et **Refaire le test**. Les 20 derniers résultats sont gardés (`user://sensi.cfg`) et la
  médiane des 5 derniers est affichée : refais le test 2 ou 3 jours de suite et garde la valeur qui revient.
- Échap met en pause ; le menu principal, F1 à F5 ou un changement de sensi dans les réglages abandonnent le test.
  Aucun score ni record n'est enregistré pour ces manches.

## Performance

- Rendu **Compatibility** (OpenGL) : la scène est simple (pas d'ombres ni d'effets), ce rendu donne
  environ 35 % d'images par seconde en plus que Forward+ pour un résultat identique à l'écran.
- FPS non bloqués, V-Sync coupée, MSAA désactivé, pas d'ombres.
- Physique à 128 Hz, caméra interpolée à chaque image.
- Reprise de précision après un mouvement, mesurée en jeu : 109 ms en relâchant la touche, 102 ms en
  contre-strafe (Riot : 110 ms et 104 ms).
- Souris lue sans lissage (`Input.UseAccumulatedInput = false`).
- Les tirs sont calculés mathématiquement (rayon/sphère et rayon/boîte), sans moteur physique.
- Bots : ligne de vue recalculée 120 fois par seconde au plus, pose accroupie recalculée seulement quand elle change.
- Navigation : la grille de la map et ses zones reliées sont calculées au chargement ; une recherche de chemin
  prend moins de 2 ms, et toute la logique des 20 bots reste sous 2 ms par image en jeu.
