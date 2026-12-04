#!/usr/bin/env bash
# Writes the interiors of the Outer Planets Mod (OPM) and Minor Planets Expansion (MPE) bodies (part 7, first step: Lucas
# asked for their differentiation and biomes; caves come later). Each file loads only with its planet pack
# (SUBTERRA_BODY:NEEDS[OPM] / [MPE]). Layers that depend on the surface biome come first in a body's list: the first layer
# that applies at a depth wins (Strata.LayerAt), so a biome's own rock (a sea's basalt, a basin's nitrogen ice) lies over
# the body's general column there. Biome names are the planet packs' own. Temperatures from the distance to the sun.
# The gas and ice giants (Sarnus, Urlum, Neidon) have no terrain: left for later (notes: gas giant interiors).
# [Claude, revisar]
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/body-cfg-lib.sh

head_pack() { # pack body prefix temp comment
  cat <<EOF
// Subterra: the insides of $2 ($1): $5. Loads only with $1.
SUBTERRA_BODY:NEEDS[$1]
{
	body = $2
	idPrefix = $3
	caveScienceMultiplier = 1.5
	siteScienceMultiplier = 2.0
EOF
  # Body-level keys a body needs (EXTRA, e.g. Slate's maxCaveDepth), before its nodes.
  [ -n "${EXTRA:-}" ] && printf "$EXTRA"
  cat <<EOF
	GEOTHERM
	{
		surfaceMeanTemp = $4
	}
	STRATA
	{
EOF
}

foot() { printf '\t}\n}\n'; }

# Rock kinds shared by the bodies below (name top bottom hardness density gradient tint [where] [yields]).
regolith() { layer Regolith 0 "$1" 0.15 1.6 4 "0.55,0.53,0.50"; }
iceRegolith() { layer IceRegolith 0 "$1" 0.2 1.0 1 "0.72,0.74,0.76"; }

write() { # pack body
  local out="GameData/Subterra/Bodies/$1/$2.cfg"
  mkdir -p "$(dirname "$out")"
  cat > "$out"
  echo "wrote $out"
}

# ---------------------------------------------------------------------------------------------------------------------
# OPM content (Lucas, 2026-12-03: the OPM bodies looked very incomplete, without content at all; layers were missing,
# round the oceans too). Each body: a fuller column, procedural caves where its biomes suit them, named sites (placed by
# biome: snapBiome moves them there in the game, the coordinates are only a hint; sealed copies elsewhere in the biome),
# props, and the oceans thought plausible for moons like these (Titan, Triton, Pluto; thin ones as those proposed for
# Ariel and Titania). [Claude, revisar]
# ---------------------------------------------------------------------------------------------------------------------

# A node placed by metres from a site's first point: radius lat0 lon0 north east, then node's own arguments from depth on.
bnode() {
  local r=$1 la0=$2 lo0=$3 n=$4 e=$5; shift 5
  local la lo
  la=$(awk -v a="$la0" -v r="$r" -v n="$n" 'BEGIN { printf "%.5f", a + n / (r * 3.14159265 / 180) }')
  lo=$(awk -v a="$la0" -v o="$lo0" -v r="$r" -v e="$e" 'BEGIN { c = cos(a * 3.14159265 / 180); printf "%.5f", o + e / (r * 3.14159265 / 180 * c) }')
  node "$la" "$lo" "$@"
}
# A site placed by biome: name biome copies.
bsite() { site_head "$1"; printf '\t\tsnapBiome = %s\n' "$2"; [ "${3:-0}" != 0 ] && printf '\t\tcopies = %s\n' "$3"; return 0; }
field() { # name style biomes per10k width length roof spacing branch chamber hidden seed [waterChance [waterColour]]
  printf '\tTUBE_FIELD\n\t{\n\t\tname = %s\n' "$1"
  [ "$2" != lava ] && printf '\t\tstyle = %s\n' "$2"
  printf '\t\tbiomes = %s\n\t\tnetworksPer10k = %s\n\t\twidth = %s\n\t\tlength = %s\n\t\troofDepth = %s\n\t\tskylightSpacing = %s\n\t\tbranchChance = %s\n\t\tchamberChance = %s\n\t\thiddenChance = %s\n\t\tseed = %s\n' "$3" "$4" "$5" "$6" "$7" "$8" "$9" "${10}" "${11}" "${12}"
  [ -n "${13:-}" ] && printf '\t\twaterChance = %s\n' "${13}"
  [ -n "${14:-}" ] && printf '\t\twaterColour = %s\n' "${14}"
  printf '\t}\n'
}
ocean() { # ceilingPole ceilingEquator thickness density temperature colour [extra lines]
  printf '\tOCEAN\n\t{\n\t\tceilingPole = %s\n\t\tceilingEquator = %s\n\t\tthickness = %s\n\t\tdensity = %s\n\t\ttemperature = %s\n\t\tcolour = %s\n' "$1" "$2" "$3" "$4" "$5" "$6"
  [ -n "${7:-}" ] && printf "$7"
  printf '\t}\n'
}
rocks() { # the props of rocky caves
  scatter BreakdownBoulders "Subterra/Props/Boulder01, Subterra/Props/Boulder02, Subterra/Props/Boulder03" floor "TubeGallery, TubeChamber, TubeBranch" 1.2 "0.3, 4" 0.6 true 0.035 0.62 3 0.3
  scatter SkylightRubble "Subterra/Props/RubbleCone01, Subterra/Props/Boulder03" skylightRubble "" 2.5 "0.6, 4.5" 0.5 true 0.02 0.3 2.5 0.25
}
ices() { # the props of icy caves
  scatter IceCrystals "Subterra/Props/IceCluster01" floor "TubeGallery, TubeChamber, TubeBranch, FrozenVault" 1 "0.4, 1.8" 0.8 false 0.02 0.3 1.5 0.15
  scatter IceDrips "Subterra/Props/IceIcicle01" ceiling "TubeGallery, TubeChamber, TubeBranch" 0.6 "0.5, 1.5" 1 false
  scatter IceColumns "Subterra/Props/IceColumn01" floor "TubeChamber, TubeGallery" 0.12 "0.6, 2.5" 0 true 0.03 0.5 2 0.05
  scatter SkylightRubble "Subterra/Props/RubbleCone01, Subterra/Props/Boulder03" skylightRubble "" 2 "0.5, 3.5" 0.5 true 0.02 0.3 2.5 0.25
}
geodes() { # crystals lining geodes
  local where
  for where in floor wall ceiling; do
    scatter "GeodeCrystals_$where" "Subterra/Props/GeodeCrystal01, Subterra/Props/GeodeCrystal02, Subterra/Props/GeodeCrystal03" $where "Geode" 5 "0.5, 2.5" 1 false 0.02 -1 2
  done
}
# The lid, convecting ice, ocean, sea floor of an icy moon's column (as Vall's): top iceBottom floorBottom; the ocean's
# own node is written after the strata.
shell() { # top lid iceBottom floorBottom
  layer WaterIce "$1" "$2" 0.5 0.95 0.3 "0.70,0.74,0.78" "*" "Water:0.04;Ammonia:0.005"
  layer ConvectiveIce "$2" "$3" 0.4 0.95 1.5 "0.60,0.66,0.72" "*" "Water:0.04"
  layer Serpentinite "$3" "$4" 0.6 2.6 3 "0.36,0.44,0.36" "*" "Water:0.02"
}

# --- Sarnus's moons (about 95 K) --------------------------------------------------------------------------------------
# Hale: a moonlet in the rings, like Pan or Daphnis: ring dust gathered on a core of icy rubble.
{ head_pack OPM Hale HL 95 "a 6 km moonlet in Sarnus's rings, like Pan: ring dust gathered over icy rubble and a denser heart"
  layer RingDust 0 400 0.15 0.6 0 "0.80,0.80,0.82" "*" "Water:0.02"
  layer Rubble 400 4500 0.3 1.0 0 "0.62,0.62,0.64"
  layer IceRockMix 4500 6000 0.45 1.4 0 "0.52,0.50,0.48"
  printf '\t}\n'
  bsite HaleRubbleVault "Amarius Region" 1
  bnode 6000 10 30 0 0 20 20 12 skylight 6
  bnode 6000 10 30 120 60 260 60 40 chamber
  bnode 6000 10 30 260 80 420 30 20 end
  edge 0 1 0.6 0.2; edge 1 2 0.6 0.2
  printf '\t}\n'
  field HaleGaps rubble "Macula, Amarius Region, Base" 60 "5, 25" "400, 1200" "10, 60" "500, 1000" 0.5 0.3 0.5 121
  ices
  printf '}\n'; } | write OPM Hale

# Ovok: an egg of ice like Methone, smooth under a deep blanket of fine ice dust; the Scarring cracked open.
{ head_pack OPM Ovok OV 95 "a 26 km egg of ice like Methone: deep fluffy ice dust, a crust cracked open in the Scarring, dirty ice, rock and ice at its heart"
  layer FluffyRegolith 0 600 0.1 0.5 0.3 "0.80,0.80,0.80" "*" "Water:0.02"
  layer FracturedIce 600 4000 0.3 0.8 0.5 "0.66,0.66,0.66" "*" "Water:0.03"
  layer DirtyIce 4000 20000 0.35 1.0 0.5 "0.60,0.58,0.55" "*" "Water:0.03"
  layer IceRockMix 20000 26000 0.5 1.6 0.3 "0.50,0.48,0.45"
  printf '\t}\n'
  bsite OvokScarRift Scarring 2
  bnode 26000 -20 40 0 0 30 20 30 skylight 5
  bnode 26000 -20 40 400 150 120 20 60 chamber
  bnode 26000 -20 40 900 250 220 20 40 end
  edge 0 1 0.2 0.1; edge 1 2 0.2 0.1
  printf '\t}\n'
  field OvokScars fissure "Scarring" 10 "5, 30" "500, 3000" "10, 80" "800, 2000" 0.4 0.3 0.5 122
  field OvokVoids rubble "Macula Oblongata, Tasi Region, Base" 3 "8, 40" "400, 1500" "20, 120" "800, 2000" 0.5 0.3 0.6 123
  ices
  printf '}\n'; } | write OPM Ovok

# Slate (Lucas, 2026-11-21, notes "Slate (OPM): rastros de un océano antiguo"): its lore says it had air and lost it in a
# cataclysm, so it keeps the traces of a lost ocean: old karst dissolved by water that is gone, salt and gypsum where the
# sea dried, fossil sea floors of banded sediments with mineral veins, petrified hydrothermal chimneys, pockets of brine
# that survived deep down; and of the cataclysm: deep impact fractures, buried impact melt, a cavern opened by the shock.
# Its caves are the deepest and most varied of the system (karst, tubes, fissures, collapse vaults; more giant vaults and
# narrow passages than elsewhere, levels joined by shafts), deeper than Tylo's, a few into the mantle: Slate is dead, its
# inside cold and solid, and cold rock holds voids deeper (voidStrengthScale; realism would close them at 10-20 km with
# its gravity, so this is the lore's exception). The crust is a Moon-like 16 km (about 3 % of the radius), so the deepest
# shafts reach the mantle. No partial melt left: no asthenosphere, a small liquid outer core. [Claude, revisar]
{ EXTRA='	maxCaveDepth = 20000
	voidStrengthScale = 2.5
' head_pack OPM Slate SL 95 "a large dead rocky moon that lost its air and sea in a cataclysm: fossil sea floors, salt and brine, old karst, lava tubes, impact fractures, the deepest caves of the system reaching its cold mantle"
  layer PolarIce 8 2000 0.35 0.95 3 "0.70,0.74,0.80" "Poles" "Water:0.04"
  layer ImpactMeltBreccia 8 1500 0.55 2.9 4 "0.34,0.32,0.31" "Dorian Crater, Impact Craters"
  # The old sea basins: salt and gypsum over the fossil sea floor, over the basalt of the basins' floors.
  seas="Northern Sea, Southern Sea, Eudae Bay, Robau Bay, Kowgan Archipelago, Northern Islands, Southern Islands"
  layer Evaporites 8 600 0.35 2.2 4 "0.80,0.76,0.66" "$seas" "Water:0.01"
  layer FossilSeafloor 600 2500 0.5 2.5 4 "0.58,0.52,0.42" "$seas" "Water:0.02"
  layer MareBasalt 2500 5000 0.6 3.1 4 "0.36,0.35,0.34" "$seas"
  layer VolcanicBasalt 8 3000 0.65 3.0 6 "0.30,0.28,0.27" "Orodruin Chaos, Mount Nehelennia"
  # River valleys of the wet age: layers of sediment the rivers laid down.
  layer LayeredSediments 8 1500 0.4 2.3 4 "0.62,0.54,0.44" "Augustus Valley, Tygoo Valley" "Water:0.01"
  regolith 8
  layer AnorthositeBreccia 8 4000 0.55 2.8 3 "0.62,0.61,0.58"
  layer Megaregolith 4000 9000 0.65 2.9 3 "0.50,0.49,0.46" "*" "Water:0.01"
  layer LowerCrust 9000 16000 0.75 3.0 3 "0.45,0.43,0.40"
  layer LithosphericMantle 16000 250000 0.88 3.3 3 "0.44,0.48,0.32"
  layer LowerMantle 250000 410000 0.92 3.5 5 "0.42,0.30,0.22"
  layer CoreMantleBoundary 410000 420000 0.95 5.0 10 "0.40,0.20,0.14"
  layer OuterCore 420000 450000 0.5 7.0 2 "0.72,0.40,0.16"
  layer InnerCore 450000 540000 0.98 8.0 1 "0.80,0.62,0.36"
  printf '\t}\n'
  # The Abyss: from a doline in an old bay down through karst halls, shafts and vaults to the mantle, 18 km down.
  bsite SlateAbyss "Eudae Bay" 1
  bnode 540000 -20 30 0 0 40 60 30 skylight 25
  bnode 540000 -20 30 600 200 300 150 80 chamber
  bnode 540000 -20 30 750 250 1500 40 40
  bnode 540000 -20 30 900 500 2000 250 120 chamber
  bnode 540000 -20 30 1150 600 4500 40 40
  bnode 540000 -20 30 1400 900 5000 400 250 chamber
  bnode 540000 -20 30 1800 1000 8000 40 40
  bnode 540000 -20 30 2100 1300 9000 300 150 chamber
  bnode 540000 -20 30 2600 1400 13000 40 40
  bnode 540000 -20 30 2900 1700 14000 250 120 chamber
  bnode 540000 -20 30 3400 1800 17000 40 40
  bnode 540000 -20 30 3700 2100 18000 150 80 end
  for i in 0 1 2 3 4 5 6 7 8 9 10; do edge $i $((i + 1)) 0.3 0.1; done
  printf '\t}\n'
  # A great lava tube down the flank of Mount Nehelennia: a collapse skylight, two halls, a sealed end.
  bsite SlateNehelenniaTube "Mount Nehelennia" 2
  bnode 540000 15 -40 0 0 40 70 35 skylight 22
  bnode 540000 15 -40 1500 900 70 140 60 chamber
  bnode 540000 15 -40 3200 1500 90 110 50
  bnode 540000 15 -40 4600 2600 110 160 70 chamber
  bnode 540000 15 -40 6000 3000 130 80 40 end
  for i in 0 1 2 3; do edge $i $((i + 1)) 0.4 0.05; done
  printf '\t}\n'
  # Brine that survived: a pocket of the old sea's water, salty and dark, kilometres under a basin; sealed.
  bsite SlateBrinePocket "Southern Sea" 3
  bnode 540000 -40 -120 0 0 4500 1600 200 lake "" "" "0.30,0.24,0.14"
  printf '\t}\n'
  # Petrified chimneys of the old sea floor's hot springs, in a hall inside the fossil sea floor; sealed.
  bsite SlateFossilVents "Northern Sea" 2
  bnode 540000 40 60 0 0 2000 220 90 chamber
  bnode 540000 40 60 300 200 2100 120 60 end
  edge 0 1 0.3 0.1
  printf '\t}\n'
  # The Shock Cavern: a vault the cataclysm's impact tore open under Dorian Crater; sealed.
  bsite SlateShockCavern "Dorian Crater" 0
  bnode 540000 0 0 0 0 3000 500 300 chamber
  printf '\t}\n'
  # A geode under a crater's floor: water once moved through the shattered rock and lined a void with crystals; sealed.
  bsite SlateCraterGeode "Impact Craters" 3
  bnode 540000 -30 100 0 0 60 50 35 geode
  printf '\t}\n'
  field SlateKarst karst "$seas, Augustus Valley, Tygoo Valley" 2 "8, 120" "1000, 8000" "20, 3000" "1500, 5000" 0.5 0.25 0.5 124 0.15 "0.30,0.24,0.14"
  field SlateLavaTubes lava "Orodruin Chaos, Mount Nehelennia, Northern Sea, Southern Sea" 1.5 "20, 250" "1000, 12000" "15, 120" "1500, 5000" 0.4 0.15 0.5 125
  field SlateRifts fissure "Dorian Crater, Impact Craters, Augustus Valley, Tygoo Valley, Gorgoroth Plateau, Dagorlad Region" 1.5 "10, 80" "1000, 8000" "20, 8000" "1500, 4000" 0.5 0.25 0.5 143
  # Deep collapse vaults all over, hidden (found by radar, reached by drilling): giant rooms and narrow links.
  field SlateDeepVaults karst "$seas, Augustus Valley, Tygoo Valley, Gorgoroth Plateau, Dagorlad Region, Muil Hills, Impact Craters, Dorian Crater" 0.5 "20, 500" "1500, 10000" "3000, 15000" "5000, 20000" 0.4 0.6 1 144
  rocks
  scatter LavaDrips "Subterra/Props/Lavacicle01" ceiling "TubeGallery, TubeChamber, TubeBranch" 0.6 "0.5, 1.5" 1 false
  scatter Dripstone "Subterra/Props/Stalagmite01" floor "TubeGallery, TubeChamber" 0.3 "0.5, 3" 0 true 0.03 0.4 2 0.1
  scatter FossilChimneys "Subterra/Props/Stalagmite01" floor "TubeChamber" 3 "3, 12" 0 true 0.05 -1 1.5 0.1 "SlateFossilVents"
  scatter BrineSalt "Subterra/Props/SaltCubes01" floor "SubglacialLake" 0.8 "0.3, 2" 0 false 0.05 0.35 1.5 0.15 "SlateBrinePocket"
  geodes
  rule Water "" PolarIce 3 ""
  rule Water "" FossilSeafloor 2 ""
  rule Ore TubeChamber "" 1.5 ""
  printf '}\n'; } | write OPM Slate


# Tekto: like Titan. Organic sediments and lakes of methane on a crust of methane clathrate (ice that holds methane in its
# cages, the store that keeps its air supplied), warm ice under it, an ocean of water and ammonia some 10-14 km down,
# hydrated rock under the ocean. Its lowlands dissolve like karst (methane rain on organic rock, as on Titan).
{ head_pack OPM Tekto TK 95 "a hazy moon like Titan: organic dust and methane lakes over a clathrate crust, karst caves, an ocean of water and ammonia under the ice, hydrated rock below"
  layer HydrocarbonSediments 0 400 0.25 1.1 1 "0.32,0.28,0.18" "Twin Lakes, Medikohl Lake, Antenor Lake, Vexxus Lake, Silisko Sea, Inland Lagoons" "LqdMethane:0.03"
  layer TholinSediments 0 60 0.2 1.2 1 "0.55,0.40,0.22"
  layer MethaneClathrate 60 5000 0.4 0.95 0.6 "0.62,0.60,0.52" "*" "LqdMethane:0.02;Water:0.02" "LqdMethane:0.15"
  layer ConvectiveIce 5000 44000 0.4 0.95 1.5 "0.60,0.66,0.72" "*" "Water:0.04;Ammonia:0.01"
  layer Serpentinite 44000 60000 0.6 2.6 3 "0.36,0.44,0.36" "*" "Water:0.02"
  layer RockyMantle 60000 230000 0.85 3.0 3 "0.46,0.36,0.26"
  layer IronCore 230000 280000 0.95 5.0 1.5 "0.62,0.42,0.22"
  printf '\t}\n'
  # A karst cavern by the sea, half-flooded with methane and ethane: a doline, a hall with an amber lake, a sealed end.
  bsite TektoMethaneCavern "Witvoogd Peninsula" 2
  bnode 280000 20 60 0 0 30 40 30 skylight 15
  bnode 280000 20 60 500 300 70 120 45 chamber "" 10 "0.34,0.22,0.06"
  bnode 280000 20 60 1100 500 90 60 30 end
  edge 0 1 0.6 0.08; edge 1 2 0.6 0.08
  printf '\t}\n'
  # Under the Geomagnetic Anomaly: a sealed vault lined with magnetite (the rock that makes the anomaly).
  bsite TektoAnomalyVault "Geomagnetic Anomaly" 1
  bnode 280000 0 0 0 0 150 60 40 geode
  printf '\t}\n'
  field TektoKarst karst "Tande Region, Pozine Region, Mammon Region, Det Region, Adnomimon Region, Dis Region, Sylandro Region, Witvoogd Peninsula, Malebolge Peninsula" 2 "8, 60" "500, 4000" "10, 80" "1500, 4000" 0.5 0.2 0.5 126 0.3 "0.34,0.22,0.06"
  field TektoConduits conduit "Mount Avaritia, Sarbian Islands, Belial Island, Rhat Island" 2 "15, 40" "500, 1500" "15, 40" "1000, 3000" 0.3 0.3 0.3 147
  field TektoRifts fissure "Polar Rifts" 3 "10, 50" "1000, 5000" "20, 120" "1500, 4000" 0.5 0.2 0.5 127
  ices
  scatter TholinDrifts "Subterra/Props/DustDrift01" floor "TubeGallery, TubeChamber, TubeBranch" 0.5 "0.5, 2" 0.9 false 0.03 0.4 1.5 0.2
  geodes
  rule LqdMethane "" MethaneClathrate 2 ""
  ocean 10000 14000 30000 1050 270 "0.05, 0.10, 0.12" '\t\t// Ammonia keeps it liquid; brinicle-like towers hang from its ceiling. [Claude, revisar]\n\t\ttowerChance = 0.2\n\t\ttowerLength = 200\n'
  printf '}\n'; } | write OPM Tekto

# --- Urlum's moons (about 67 K) ---------------------------------------------------------------------------------------
# Polta (notes: the best candidate of the system): Urlum's tides keep it warm, so as Europa: thin ice (a few km) over an
# ocean, smooth swirled plains of ammonia-rich cryolava, lakes perched in the ice under them, hot springs on the ocean
# floor. [Claude, revisar]
{ head_pack OPM Polta PT 67 "a tidally warmed icy moon like Europa and Ariel: thin ice over an ocean with hot springs, lakes perched in the ice, swirled plains of cryolava, a labyrinth of rifts, rock below"
  layer AmmoniaIce 20 1500 0.35 0.95 0.8 "0.74,0.80,0.74" "Arsonide Plains, Salcedo Plains, Falkor Plains" "Water:0.03;Ammonia:0.03"
  iceRegolith 20
  shell 20 2000 20000 30000
  layer RockyMantle 30000 190000 0.85 3.0 3 "0.46,0.36,0.26"
  layer IronCore 190000 220000 0.95 5.0 1.5 "0.62,0.42,0.22"
  printf '\t}\n'
  # Jareth Labyrinth: slots opened along crossing faults, rooms where they meet.
  bsite PoltaLabyrinth "Jareth Labyrinth" 2
  bnode 220000 -10 20 0 0 25 20 40 skylight 7
  bnode 220000 -10 20 600 0 80 40 70 chamber
  bnode 220000 -10 20 1300 400 120 20 50 end
  bnode 220000 -10 20 900 -700 110 20 50 end
  edge 0 1 0.1 0.1; edge 1 2 0.1 0.1; edge 1 3 0.1 0.1
  printf '\t}\n'
  # A lake perched in the ice under the swirled plains (as under Europa's chaos), giving itself away by a vent.
  bsite PoltaSwirlLake "Falkor Plains" 2
  bnode 220000 20 -60 0 0 1200 1400 160 lake 12 "" "0.06,0.16,0.18"
  printf '\t}\n'
  field PoltaRifts fissure "Eidilleg Valley, Jareth Labyrinth" 3 "8, 50" "800, 5000" "15, 120" "1500, 4000" 0.5 0.25 0.5 128
  field PoltaConduits conduit "Arsonide Plains, Salcedo Plains, Falkor Plains" 1.5 "15, 40" "500, 1500" "15, 40" "1000, 3000" 0.3 0.3 0.3 129
  ices
  rule Water "" WaterIce 2 ""
  ocean 2000 5000 15000 1020 270 "0.05, 0.14, 0.16" '\t\t// Hot springs on its floor (the notes: the likeliest place for life). [Claude, revisar]\n\t\tventChance = 0.6\n\t\ttowerChance = 0.25\n\t\ttowerLength = 150\n\t\tpillarChance = 0.2\n\t\tpillarRadius = 120\n'
  printf '}\n'; } | write OPM Polta


# Priax: a small icy moon; the leading side cratered, the trailing side darkened by dust; pit-crater chains over tubes.
{ head_pack OPM Priax PX 67 "a small icy moon: a dark dust coat on its trailing side, pit-crater chains over hollow tubes, fractured and dirty ice, a rocky core"
  layer DarkDustCoat 0 3 0.15 1.3 0.5 "0.30,0.28,0.26" "Trailing Craters"
  iceRegolith 30
  layer FracturedIce 30 8000 0.3 0.8 0.5 "0.66,0.66,0.66" "*" "Water:0.03"
  layer DirtyIce 8000 50000 0.35 1.0 0.5 "0.60,0.58,0.55" "*" "Water:0.03"
  layer IceRockMix 50000 60000 0.5 1.6 0.3 "0.50,0.48,0.45"
  layer RockyCore 60000 74000 0.6 1.8 0.3 "0.44,0.42,0.40"
  printf '\t}\n'
  # The Catena: a straight tube under a chain of pits, three of them open into it.
  bsite PriaxCatena "Crater Chains" 2
  bnode 74000 5 -60 0 0 20 30 20 skylight 12
  bnode 74000 5 -60 400 100 30 50 25 skylight 14
  bnode 74000 5 -60 800 200 45 90 40 chamber
  bnode 74000 5 -60 1200 300 40 50 25 skylight 12
  bnode 74000 5 -60 1600 400 50 35 20 end
  for i in 0 1 2 3; do edge $i $((i + 1)) 0.1 0.05; done
  printf '\t}\n'
  field PriaxCatenae lava "Crater Chains" 10 "15, 80" "1000, 6000" "20, 100" "500, 900" 0.2 0.1 0.2 130
  field PriaxVoids rubble "Badie Region, Sido Region, Leading Craters, Trailing Craters" 2 "8, 40" "400, 1500" "20, 150" "800, 2000" 0.5 0.3 0.6 131
  ices
  printf '}\n'; } | write OPM Priax

# Wal (notes: walnut-shaped, an equatorial ridge raised by Tal's tides, as Iapetus): cracks and ice caves along the ridge;
# no ocean now: the old one froze (an ice of refrozen water and ammonia). Dark like Iapetus's leading side. [Claude, revisar]
{ head_pack OPM Wal WL 67 "a dark walnut-shaped moon like Iapetus: cracks and ice caves along its equatorial ridge, rift valleys and a pit chain, an icy crust over an ocean frozen long ago, rock and iron below"
  layer DarkDustCoat 0 4 0.15 1.3 0.5 "0.28,0.26,0.25"
  regolith 10
  layer IcyCrust 10 14000 0.45 1.8 2 "0.56,0.55,0.53" "*" "Water:0.02"
  layer RefrozenOcean 14000 40000 0.45 0.95 0.8 "0.62,0.66,0.70" "*" "Water:0.04;Ammonia:0.02"
  layer Serpentinite 40000 55000 0.6 2.6 3 "0.36,0.44,0.36" "*" "Water:0.02"
  layer RockyMantle 55000 300000 0.85 3.0 3 "0.46,0.36,0.26"
  layer OuterCore 300000 335000 0.5 7.0 2 "0.72,0.40,0.16"
  layer InnerCore 335000 370000 0.98 8.0 1 "0.80,0.62,0.36"
  printf '\t}\n'
  # The Ridge Caves: cracks opened along the crest of the equatorial ridge as it rose, their tops near the ground.
  bsite WalRidgeCaves "Gault Mountains" 3
  bnode 370000 0 60 0 0 30 20 50 skylight 8
  bnode 370000 0 60 0 900 90 60 80 chamber
  bnode 370000 0 60 0 2000 140 20 60
  bnode 370000 0 60 0 3000 180 80 70 chamber
  bnode 370000 0 60 0 3800 200 20 40 end
  for i in 0 1 2 3; do edge $i $((i + 1)) 0.1 0.1; done
  printf '\t}\n'
  bsite WalChronisterRift "Chronister Valley" 2
  bnode 370000 30 120 0 0 40 20 60 skylight 9
  bnode 370000 30 120 1200 200 120 60 90 chamber
  bnode 370000 30 120 2600 500 180 25 70 end
  edge 0 1 0.1 0.1; edge 1 2 0.1 0.1
  printf '\t}\n'
  bsite WalManarkCatena "Manark Crater Chain" 1
  bnode 370000 -20 -100 0 0 30 40 25 skylight 16
  bnode 370000 -20 -100 800 0 45 70 35 skylight 18
  bnode 370000 -20 -100 1600 100 70 120 50 chamber
  bnode 370000 -20 -100 2400 150 80 50 30 end
  for i in 0 1 2; do edge $i $((i + 1)) 0.1 0.05; done
  printf '\t}\n'
  field WalRidge fissure "Boreth Mountains, Gault Mountains, Pandro Mountains" 3 "10, 60" "1000, 6000" "20, 150" "1000, 3000" 0.5 0.3 0.4 145
  field WalRifts fissure "Chronister Valley, Misucat Valley" 1.5 "10, 60" "1000, 6000" "20, 150" "1500, 4000" 0.5 0.25 0.5 132
  field WalCatenae lava "Manark Crater Chain" 8 "15, 80" "1000, 6000" "20, 100" "500, 1200" 0.2 0.1 0.2 133
  rocks
  ices
  printf '}\n'; } | write OPM Wal


# Tal: the shard of a dead world's iron core (OPM: rich in metal ores, shines like metal).
{ head_pack OPM Tal TL 67 "a 22 km shard of iron core like 16 Psyche: frosted metal dust, a metal-and-rock breccia, iron-nickel with pockets of pallasite"
  layer MetalRegolith 0 30 0.3 2.8 1 "0.66,0.66,0.68" "*" "Water:0.01"
  layer Mesosiderite 30 4000 0.8 4.8 1 "0.56,0.54,0.52"
  layer IronNickel 4000 22000 0.92 6.8 0.5 "0.70,0.68,0.66"
  printf '\t}\n'
  inclusion TalPallasite1 30 -60 4200 1600 0.3 0.85 4.8 "0.60,0.62,0.34" "Ore:0.05;MetallicOre:0.08"
  inclusion TalPallasite2 -40 100 4800 1200 0.3 0.85 4.8 "0.60,0.62,0.34" "Ore:0.05;MetallicOre:0.08"
  # The pallasite lies where core and mantle met, at the foot of the mesosiderite. Geodes inside its pockets: olivine crystals grown into a void the metal left as it shrank cooling. Sealed:
  # found by the radar or the gravimeter, reached by drilling through metal.
  site_head TalPallasiteGeode
  node 30 -60 4200 70 45 geode
  printf '\t}\n'
  printf '\tTUBE_SITE\n\t{\n\t\tname = TalPallasiteGeode_2\n\t\tdisplayName = #Subterra_Site_TalPallasiteGeode\n'
  node -40 100 4800 50 35 geode
  printf '\t}\n'
  # The Widmanstätten Cavern (the notes: Tal's own sign): a void where the metal shrank as it cooled, its walls the
  # iron-nickel's crossing plates grown huge, like a geode of metal; sealed. [Claude, revisar]
  bsite TalWidmanstattenCavern "Sigley Region" 2
  bnode 22000 50 0 0 0 4500 160 70 chamber
  bnode 22000 50 0 200 150 4700 80 40 end
  edge 0 1 0.3 0.1
  printf '	}
'
  field TalCracks fissure "Dunrana Region, Sigley Region" 8 "5, 30" "400, 2000" "10, 80" "800, 2000" 0.4 0.3 0.5 134
  rocks
  geodes
  scatter MetalPlates "Subterra/Props/GeodeCrystal02, Subterra/Props/GeodeCrystal03" wall "TubeChamber" 4 "1, 5" 1 false 0.02 -1 1.5 0 "TalWidmanstattenCavern"
  rule MetallicOre "" IronNickel 3 ""
  rule Ore "" Mesosiderite 2 ""
  printf '}\n'; } | write OPM Tal

# --- Neidon's moons (about 52 K) and Plock with Karen (about 47 K) ----------------------------------------------------
# Thatmo: like Triton: nitrogen plains with geysers, cantaloupe hills (blobs of ice that rose through the crust), a young
# surface over an ocean kept warm by the tides of its capture.
{ head_pack OPM Thatmo TH 52 "a moon like Triton: nitrogen plains with geysers, cantaloupe hills of risen ice, an ice shell over an ocean of water and ammonia, rock and iron below"
  layer NitrogenIce 0 800 0.15 1.0 0.5 "0.82,0.78,0.72" "Kadavo Plains, Dathomir Plains, Chuchito Plains"
  layer DiapiricIce 20 3000 0.4 0.95 0.8 "0.70,0.66,0.60" "Bardotta Hills, Serenno Hills, Onderon Hills" "Water:0.03"
  iceRegolith 20
  shell 20 12000 50000 65000
  layer RockyMantle 65000 250000 0.85 3.0 3 "0.46,0.36,0.26"
  layer IronCore 250000 286000 0.95 5.0 1.5 "0.62,0.42,0.22"
  printf '\t}\n'
  # A geyser's root: sunlight through clear nitrogen ice warms the dark dust under it; the gas gathers in a hollow and
  # bursts up a vent.
  bsite ThatmoGeyserRoot "Kadavo Plains" 3
  bnode 286000 -75 10 0 0 20 20 20 skylight 5
  bnode 286000 -75 10 150 60 60 40 25 chamber
  edge 0 1 0.3 0.1
  printf '\t}\n'
  field ThatmoConduits conduit "Kadavo Plains, Dathomir Plains, Chuchito Plains" 1 "15, 40" "500, 1500" "15, 40" "1000, 3000" 0.3 0.3 0.3 135
  field ThatmoHills fissure "Bardotta Hills, Serenno Hills, Onderon Hills, Rhat Highlands" 1.5 "8, 50" "800, 4000" "15, 120" "1500, 4000" 0.5 0.25 0.5 136
  ices
  ocean 20000 30000 20000 1030 255 "0.04, 0.09, 0.14" '\t\ttowerChance = 0.2\n\t\ttowerLength = 150\n'
  printf '}\n'; } | write OPM Thatmo

# Nissee (notes: its surface looks like marble, as Nereid): ice veined light and dark like marble, and a small karst in
# it as a curiosity; a vault under its great crater. [Claude, revisar]
{ head_pack OPM Nissee NS 52 "a small dark icy moon like Nereid: ice veined like marble with a small karst in it, ice breccia under its craters, a vault under Maximus Crater, a rocky core"
  layer DarkDustCoat 0 5 0.15 1.3 0.5 "0.30,0.28,0.27"
  layer IcyBreccia 50 3000 0.4 1.1 0.5 "0.50,0.50,0.52" "Maximus Crater, Companion Craters, Young Craters"
  iceRegolith 50
  layer MarbledIce 50 5000 0.35 0.95 0.5 "0.62,0.60,0.62" "*" "Water:0.02"
  layer DirtyIce 5000 22000 0.35 1.0 0.5 "0.50,0.48,0.46" "*" "Water:0.02"
  layer RockyCore 22000 30000 0.6 1.8 0.3 "0.44,0.42,0.40"
  printf '\t}\n'
  bsite NisseeMaximusVault "Maximus Crater" 1
  bnode 30000 0 0 0 0 30 20 15 skylight 7
  bnode 30000 0 0 300 100 400 90 60 chamber
  edge 0 1 0.4 0.15
  printf '\t}\n'
  # The Marble Caves: narrow winding passages on two levels in the veined ice, a room where they meet.
  bsite NisseeMarbleCaves "Valerian Region" 1
  bnode 30000 30 90 0 0 20 20 25 skylight 6
  bnode 30000 30 90 200 100 60 25 40
  bnode 30000 30 90 350 250 80 60 50 chamber
  bnode 30000 30 90 500 200 130 20 30 end
  edge 0 1 0.6 0.15; edge 1 2 0.6 0.15; edge 2 3 0.6 0.15
  printf '\t}\n'
  field NisseeKarst karst "Valerian Region, Ancient Craters, Poles" 6 "8, 40" "400, 1500" "15, 100" "800, 2000" 0.5 0.3 0.5 137
  field NisseeVoids rubble "Maximus Crater, Companion Craters, Young Craters" 6 "8, 40" "400, 1500" "20, 150" "800, 2000" 0.5 0.3 0.6 146
  ices
  printf '}\n'; } | write OPM Nissee


# Plock: like Pluto: a basin of nitrogen ice flowing in cells (Sputnik), methane ice on its mountains, dark tholin plains,
# a cryovolcano among its foothills (Wright Mons), an ocean under the basin, rock below.
{ head_pack OPM Plock PL 47 "a dwarf planet like Pluto: a basin of nitrogen ice with a liquid base, methane ice on its mountains, dark tholin plains, cryovolcanoes, an ocean under the ice, a big rocky core"
  layer NitrogenIce 0 4000 0.15 1.0 0.5 "0.86,0.82,0.76" "Celestis Basin"
  layer MethaneIce 0 400 0.2 0.5 0.5 "0.84,0.80,0.80" "Vorash Mountains" "LqdMethane:0.02"
  layer TholinSediments 0 30 0.2 1.2 1 "0.42,0.26,0.16" "Sateda Region, Geelan Region, Abydos Region, Nexis Region"
  layer AmmoniaIce 15 1500 0.35 0.95 0.8 "0.74,0.72,0.70" "Langara Foothills" "Water:0.03;Ammonia:0.03"
  iceRegolith 15
  shell 15 20000 80000 95000
  layer RockyCore 95000 189000 0.6 2.5 1 "0.44,0.42,0.40"
  printf '\t}\n'
  # Liquid nitrogen at the bottom of the glacier, warmed from below and pressed by kilometres of ice; it gives itself
  # away by a vent and a plume.
  bsite PlockNitrogenLake "Celestis Basin" 2
  bnode 189000 20 170 0 0 3500 900 120 lake 10 "" "0.50,0.56,0.60"
  printf '\t}\n'
  # A cryovolcano's throat: a conduit down from a vent on the foothills.
  bsite PlockWrightConduit "Langara Foothills" 1
  bnode 189000 -10 -150 0 0 20 20 20 skylight 9
  bnode 189000 -10 -150 100 50 150 30 40
  bnode 189000 -10 -150 50 150 350 80 50 chamber
  edge 0 1 0.6 0.1; edge 1 2 0.6 0.1
  printf '\t}\n'
  field PlockChaos fissure "Lyrae Chaos, Vorash Mountains" 3 "8, 50" "800, 4000" "15, 120" "1500, 4000" 0.5 0.25 0.5 138
  field PlockConduits conduit "Langara Foothills" 2 "15, 40" "500, 1500" "15, 40" "1000, 3000" 0.3 0.3 0.3 139
  field PlockHills lava "Ayarza Hills, Chulak Hills, Rosas Hills, Eleusis Plains, Dakara Plains" 1 "10, 80" "500, 4000" "10, 80" "1000, 3000" 0.5 0.15 0.6 140
  ices
  rule Water "" WaterIce 2 ""
  ocean 40000 50000 30000 1050 265 "0.05, 0.11, 0.16" '\t\ttowerChance = 0.2\n\t\ttowerLength = 200\n'
  printf '}\n'; } | write OPM Plock

# Karen: like Charon: an ocean that froze long ago (its ice still full of ammonia), cracked open as it swelled; plains
# of cryolava; rock below.
{ head_pack OPM Karen KR 47 "Plock's big moon, like Charon: a frozen ocean under its ice that split the crust as it froze, plains of cryolava, rock below"
  layer AmmoniaIce 20 800 0.35 0.95 0.8 "0.74,0.74,0.70" "Faringor Plains, Vager Plains" "Water:0.03;Ammonia:0.03"
  iceRegolith 20
  layer WaterIce 20 12000 0.5 0.95 0.3 "0.70,0.74,0.78" "*" "Water:0.04"
  layer RefrozenOcean 12000 40000 0.45 0.95 0.8 "0.62,0.66,0.70" "*" "Water:0.04;Ammonia:0.02"
  layer Serpentinite 40000 50000 0.6 2.6 3 "0.36,0.44,0.36" "*" "Water:0.02"
  layer RockyCore 50000 85050 0.6 2.4 1 "0.44,0.42,0.40"
  printf '\t}\n'
  bsite KarenArralakhRift "Arralakh Valley" 2
  bnode 85050 10 -30 0 0 30 20 50 skylight 7
  bnode 85050 10 -30 700 200 100 50 80 chamber
  bnode 85050 10 -30 1500 300 160 20 60 end
  edge 0 1 0.1 0.1; edge 1 2 0.1 0.1
  printf '\t}\n'
  field KarenRifts fissure "Arralakh Valley, Padishar Plateau, Sumghai Mesa, Slekon Basin" 2 "8, 50" "800, 4000" "15, 120" "1500, 4000" 0.5 0.25 0.5 141
  field KarenConduits conduit "Faringor Plains, Vager Plains" 1 "15, 40" "500, 1500" "15, 40" "1000, 3000" 0.3 0.3 0.3 142
  ices
  printf '}\n'; } | write OPM Karen

# ---------------------------------------------------------------------------------------------------------------------
# MPE
# ---------------------------------------------------------------------------------------------------------------------
# MPE content (Lucas, 2026-12-04: only Havous and Ervo had caves; the same content as the stock planets). Each body as
# the notes have it (docs/superpowers/notes/requisitos-partes-3-7.md): Vant's equatorial troughs and old lava tubes,
# Zore's ferrovolcanic tubes, ice caves under Mracksis's tholins, Ervo's oxygen vents and glacier crevasses, Archae's
# canyon walls, Soden's time capsule, Crokslev's outburst caverns, sublimation pits on the comets, and one curiosity on
# each of the smallest. Named sites placed by biome (snapBiome), sealed copies elsewhere in it. [Claude, revisar]

# Vant, like Vesta: troughs round its equator (Divalia Fossae; MPE's biomes Equator and Valleys) with fracture caves and
# pockets of ice in their walls (MPE calls Vant mostly ice); old lava tubes in its basalt, most fallen in; the throat of
# its mud volcano (MPE's Mudcano); voids in the broken rock under its craters.
{ head_pack MPE Vant VT 179 "a small world like Vesta, melted and sorted early: a basaltic (eucrite) crust, a diogenite lower crust, an olivine mantle and an iron core; fracture caves with ice in its equatorial troughs, old lava tubes, a mud volcano's throat"
  layer MudcanoMud 0 300 0.2 1.8 2 "0.42,0.36,0.30" "Mudcano" "Water:0.02"
  regolith 20
  layer EucriteBasalt 20 8000 0.6 3.0 4 "0.40,0.38,0.36"
  layer DiogeniteLowerCrust 8000 20000 0.7 3.3 4 "0.50,0.48,0.38"
  layer LithosphericMantle 20000 48000 0.85 3.3 4 "0.44,0.48,0.32"
  layer IronCore 48000 69000 0.95 7.0 1.5 "0.62,0.42,0.22"
  printf '\t}\n'
  bsite VantDivaliaCaves "Equator" 2
  bnode 69000 0 40 0 0 30 20 60 skylight 8
  bnode 69000 0 40 150 400 90 30 80
  bnode 69000 0 40 200 900 150 90 90 chamber
  bnode 69000 0 40 150 1400 200 25 60 end
  edge 0 1 0.1 0.15; edge 1 2 0.1 0.15; edge 2 3 0.1 0.15
  printf '\t}\n'
  bsite VantOldTube "Lowlands" 2
  bnode 69000 30 100 0 0 25 60 30 skylight 15
  bnode 69000 30 100 400 300 35 70 35
  bnode 69000 30 100 900 500 45 120 45 chamber
  bnode 69000 30 100 1500 600 50 60 30 end
  edge 0 1 0.35 0.15; edge 1 2 0.35 0.15; edge 2 3 0.35 0.15
  printf '\t}\n'
  # The mud came up a pipe from a pocket of wet rock: the pipe is hollow now, a room at its root.
  bsite VantMudcanoThroat "Mudcano" 0
  bnode 69000 -20 -60 0 0 20 20 20 skylight 9
  bnode 69000 -20 -60 80 40 120 30 40
  bnode 69000 -20 -60 40 120 260 90 60 chamber
  edge 0 1 0.6 0.1; edge 1 2 0.6 0.1
  printf '\t}\n'
  field VantFossae fissure "Equator, Valleys" 2 "8, 50" "800, 4000" "20, 150" "1500, 4000" 0.5 0.25 0.5 152
  field VantTubes lava "Lowlands, Highlands" 0.8 "10, 80" "1000, 6000" "15, 80" "1500, 4000" 0.3 0.15 0.6 153
  field VantBreccia rubble "Craters, Crags" 2 "8, 40" "400, 1500" "20, 150" "800, 2000" 0.5 0.3 0.6 154
  rocks
  scatter IcePockets "Subterra/Props/IceCluster01" floor "TubeGallery, TubeChamber, TubeBranch" 0.8 "0.4, 1.6" 0.8 false 0.02 0.4 1.5 0.15 "VantDivaliaCaves"
  rule Water FrozenVault "" "" 0.05
  rule Ore TubeChamber "" 2 ""
  printf '}\n'; } | write MPE Vant

# Zore, like Psyche: a stripped iron core. Molten iron once ran over its lowlands and left tubes in the metal (the
# ferrovolcanism proposed for Psyche); cracks where the core shrank as it cooled; a sealed room of iron crystals
# (Widmanstätten pattern) under its biggest crater.
{ head_pack MPE Zore ZR 161 "a metal-rich world, a core stripped of most of its mantle: its lowlands bare metal with tubes left by flowing iron, a thin rocky remnant elsewhere cracked as the core shrank"
  layer MetalPlains 0 3000 0.85 7.2 1 "0.62,0.60,0.56" "MetalLowlands" "Ore:0.06;MetallicOre:0.05"
  regolith 10
  layer Megaregolith 10 2000 0.45 2.6 2 "0.48,0.46,0.44"
  layer LithosphericMantle 2000 6000 0.85 3.3 3 "0.44,0.48,0.32"
  layer IronCore 6000 34500 0.95 7.2 1 "0.62,0.42,0.22" "*" "Ore:0.04;MetallicOre:0.03"
  printf '\t}\n'
  bsite ZoreIronTube "MetalLowlands" 2
  bnode 34500 -10 20 0 0 20 40 25 skylight 12
  bnode 34500 -10 20 300 200 30 50 30
  bnode 34500 -10 20 600 500 40 90 40 chamber
  bnode 34500 -10 20 800 900 45 40 25 end
  edge 0 1 0.3 0.1; edge 1 2 0.3 0.1; edge 2 3 0.3 0.1
  printf '\t}\n'
  bsite ZoreKamaciteGeode "MajorCraters" 0
  bnode 34500 40 -120 0 0 400 60 50 geode
  printf '\t}\n'
  field ZoreFerroTubes lava "MetalLowlands" 2.5 "10, 60" "800, 4000" "15, 60" "1000, 3000" 0.3 0.2 0.5 155
  field ZoreShrinkCracks fissure "CraggleField, RockyHighlands" 1.5 "8, 40" "600, 3000" "15, 100" "1500, 4000" 0.5 0.2 0.5 156
  rocks
  geodes
  rule MetallicOre TubeGallery "" 2 ""
  rule Ore TubeChamber "" 2 ""
  printf '}\n'; } | write MPE Zore

# Ervo, like Eris (Lucas, 2026-12-04: oceans on Mracksis and Ervo after JWST's observations). JWST found the deuterium in
# Eris's and Makemake's methane too low for primordial ice: methane made in a warm interior, by hot water on rock or by
# cooking organics in a hot core (Grundy et al. 2024). So Ervo keeps an ocean deep under a thick shell, over hydrated rock
# warmed by its core, with vents on its floor; its oxygen (MPE: why so much is debated) is ocean water split by
# radiation and leaking up through conduits under its lakes. Crevasses in its glaciers. [Claude, revisar]
{ head_pack MPE Ervo EV2 81 "a cold world like Eris: oxygen ice lakes and glaciers over a thick ice shell; deep below an ocean warmed by a hot rocky core, where the methane JWST saw was made, its oxygen leaking up through conduits"
  layer OxygenIce 0 200 0.1 1.4 0.3 "0.72,0.78,0.86" "OxygenLakes" "Oxygen:0.05"
  layer WaterIce 0 2000 0.45 0.95 0.5 "0.64,0.68,0.72" "Glaciers, IceFields, RoughGlacierField, SmoothGlacierField, MinorGlacierField, Poles" "Water:0.05"
  layer MethaneIce 0 300 0.2 0.5 0.5 "0.80,0.78,0.76" "HighlandFlats, Mountains" "LqdMethane:0.02"
  regolith 15
  layer IcyCrust 15 30000 0.45 1.8 1 "0.56,0.55,0.53" "*" "Water:0.02"
  layer ConvectiveIce 30000 60000 0.4 0.95 1.5 "0.60,0.66,0.72" "*" "Water:0.04"
  layer Serpentinite 60000 75000 0.6 2.6 3 "0.36,0.44,0.36" "*" "Water:0.02"
  layer RockyMantle 75000 160000 0.85 3.0 3 "0.46,0.36,0.26"
  layer IronCore 160000 192000 0.95 5.0 1.5 "0.62,0.42,0.22"
  printf '\t}\n'
  # Where the oxygen comes up: a vent under a lake of oxygen ice, a pipe spiralling down to a room.
  bsite ErvoOxygenVent "OxygenLakes" 2
  bnode 192000 20 60 0 0 20 20 20 skylight 9
  bnode 192000 20 60 100 50 150 30 40
  bnode 192000 20 60 50 150 350 80 50 chamber
  edge 0 1 0.6 0.1; edge 1 2 0.6 0.1
  printf '\t}\n'
  bsite ErvoCrevasse "RoughGlacierField" 2
  bnode 192000 -40 -30 0 0 20 20 60 skylight 7
  bnode 192000 -40 -30 400 100 80 20 90
  bnode 192000 -40 -30 900 150 140 70 80 chamber
  bnode 192000 -40 -30 1300 100 170 20 50 end
  edge 0 1 0.1 0.1; edge 1 2 0.1 0.1; edge 2 3 0.1 0.1
  printf '\t}\n'
  field ErvoConduits conduit "OxygenLakes, CoastalBasins, ImpactBasin" 1 "15, 40" "500, 1500" "15, 40" "1000, 3000" 0.3 0.3 0.3 151
  field ErvoCrevasses fissure "RoughGlacierField, SmoothGlacierField, MinorGlacierField, Glaciers" 1.5 "8, 40" "800, 4000" "15, 120" "1500, 4000" 0.5 0.25 0.5 157
  field ErvoHighlands fissure "Mountains, HighlandFlats" 0.8 "8, 50" "800, 4000" "15, 120" "1500, 4000" 0.5 0.25 0.6 158
  ices
  rule Water FrozenVault "" "" 0.05
  ocean 40000 48000 14000 1050 268 "0.04, 0.10, 0.16" '\t\tventChance = 0.15\n\t\ttowerChance = 0.1\n\t\ttowerLength = 150\n'
  printf '}\n'; } | write MPE Ervo

# Archae, Ervo's moon: caves in the walls of its great canyon and the cracks beside it; a vault under its lone glacier.
{ head_pack MPE Archae AR 81 "Ervo's moon: a fractured icy crust cut by a great canyon with caves in its walls, rock and ice mixed below, a rocky core"
  layer WaterIce 0 500 0.45 0.95 0.5 "0.64,0.68,0.72" "LoneGlacier"
  iceRegolith 20
  layer FracturedIce 20 4000 0.3 0.8 0.5 "0.62,0.62,0.62" "*" "Water:0.02"
  layer IcyCrust 4000 25000 0.45 1.8 1 "0.56,0.55,0.53" "*" "Water:0.02"
  layer IceRockMix 25000 35000 0.5 1.8 0.5 "0.50,0.48,0.45"
  layer RockyCore 35000 55000 0.6 2.4 1 "0.44,0.42,0.40"
  printf '\t}\n'
  bsite ArchaeCanyonCaves "GrandCanyon" 2
  bnode 55000 0 0 0 0 30 20 50 skylight 8
  bnode 55000 0 0 200 300 80 40 70 chamber
  bnode 55000 0 0 300 700 120 25 60
  bnode 55000 0 0 450 1100 160 70 60 chamber
  bnode 55000 0 0 500 1400 180 20 40 end
  edge 0 1 0.15 0.15; edge 1 2 0.15 0.15; edge 2 3 0.15 0.15; edge 3 4 0.15 0.15
  printf '\t}\n'
  bsite ArchaeGlacierVault "LoneGlacier" 0
  bnode 55000 50 120 0 0 25 20 20 skylight 7
  bnode 55000 50 120 200 100 120 140 70 chamber
  edge 0 1 0.4 0.1
  printf '\t}\n'
  field ArchaeCanyonWalls fissure "GrandCanyon, Canyons, Cracks" 2.5 "8, 50" "800, 4000" "15, 120" "1200, 3000" 0.5 0.3 0.5 159
  field ArchaeBand fissure "Band, GrandMountains, Crags" 0.8 "8, 40" "600, 3000" "15, 100" "1500, 4000" 0.5 0.2 0.6 160
  ices
  rule Water FrozenVault "" "" 0.05
  printf '}\n'; } | write MPE Archae

# Havous, like Haumea (Lucas, 2026-12-04: could Havous hold an ocean under its surface?): squashed by its fast spin, mostly
# rock under a thin shell of crystalline ice (crystalline, not the amorphous ice of old surfaces: something renews it).
# A thin, cold ocean of ammonia water between the shell and the rock; under its blue patch (Mare Transformatio, biome
# Scar) ocean water that came up a crack froze over a lake that is still liquid. Ice caves in its crystalline mountains,
# glacier caves, and a deep crack at Point Zero. [Claude, revisar]
{ head_pack MPE Havous HV 102 "a fast-spinning, flattened world like Haumea: crystalline ice over a thin shell, a cold ammonia-water ocean, hydrated rock, a big rocky mantle and an iron core; under its blue patch new ice over a lake"
  layer FreshBlueIce 0 3000 0.4 0.95 0.5 "0.56,0.72,0.86" "Scar" "Water:0.05"
  layer WaterIce 0 1500 0.45 0.95 0.5 "0.64,0.68,0.72" "Glaciers, IceFields, Poles" "Water:0.05"
  layer CrystallineIce 15 3000 0.5 0.95 0.5 "0.80,0.83,0.86" "Highlands, Mountains, MontesTimor" "Water:0.04;Ammonia:0.01"
  regolith 15
  layer IceShell 15 6000 0.5 0.95 0.3 "0.70,0.74,0.78" "*" "Water:0.04;Ammonia:0.005"
  layer ConvectiveIce 6000 20000 0.4 0.95 1.5 "0.60,0.66,0.72" "*" "Water:0.04"
  layer Serpentinite 20000 30000 0.6 2.6 3 "0.36,0.44,0.36" "*" "Water:0.02"
  layer RockyMantle 30000 100000 0.85 3.0 3 "0.46,0.36,0.26"
  layer IronCore 100000 116666 0.95 5.0 1.5 "0.62,0.42,0.22"
  printf '\t}\n'
  bsite HavousBlueLake "Scar" 1
  bnode 116666 0 0 0 0 2500 1200 150 lake 10 "" "0.20,0.45,0.70"
  printf '\t}\n'
  bsite HavousTimorIceCaves "MontesTimor" 1
  bnode 116666 30 90 0 0 20 20 25 skylight 6
  bnode 116666 30 90 200 100 60 25 40
  bnode 116666 30 90 350 250 80 70 55 chamber
  bnode 116666 30 90 500 200 130 20 30 end
  edge 0 1 0.6 0.15; edge 1 2 0.6 0.15; edge 2 3 0.6 0.15
  printf '\t}\n'
  bsite HavousPointZeroRift "PointZero" 0
  bnode 116666 -10 -90 0 0 30 20 50 skylight 7
  bnode 116666 -10 -90 600 200 100 50 80 chamber
  bnode 116666 -10 -90 1300 300 180 20 60 end
  edge 0 1 0.1 0.1; edge 1 2 0.1 0.1
  printf '\t}\n'
  field HavousCracks fissure "Scar, VallesParvus, Slopes" 2 "8, 40" "600, 3000" "15, 100" "1200, 3000" 0.5 0.25 0.5 150
  field HavousIceKarst karst "Highlands, Mountains, MontesTimor" 1.5 "8, 40" "400, 1500" "15, 100" "800, 2000" 0.5 0.3 0.5 161
  field HavousGlacierCaves fissure "Glaciers, IceFields" 1 "8, 40" "600, 3000" "15, 100" "1500, 4000" 0.5 0.25 0.5 162
  ices
  rule Water FrozenVault "" "" 0.05
  ocean 9000 12000 7000 1040 255 "0.05, 0.13, 0.22" '\t\ttowerChance = 0.15\n\t\ttowerLength = 120\n'
  printf '}\n'; } | write MPE Havous

# Mracksis, like Makemake: JWST's methane (low deuterium, and in 2025 methane gas over its surface) points to a warm
# interior. A thin, cold, salty ocean deep under dirty ice, over hydrated rock. Ice caves under its tholin crust, the ice
# stained red by them; pits and hollows where methane and nitrogen ice turned to gas (sublimation); a vault under an old
# glacier. [Claude, revisar]
{ head_pack MPE Mracksis MR 99 "red with tholins, like Makemake: tholin plains and methane ice on a fractured crust with ice caves under the tholins; deep under dirty ice a thin cold ocean, hydrated rock, a rocky core"
  layer TholinSediments 0 200 0.2 1.2 1 "0.60,0.30,0.18" "TholinField, Maria, LesserMare"
  layer WaterIce 0 800 0.45 0.95 0.5 "0.70,0.62,0.60" "IceFields, Glaciers" "Water:0.05"
  layer MethaneIce 0 150 0.2 0.5 0.5 "0.80,0.66,0.60" "Planitia" "LqdMethane:0.02"
  iceRegolith 20
  layer FracturedIce 20 5000 0.3 0.8 0.5 "0.66,0.58,0.56" "*" "Water:0.03"
  layer DirtyIce 5000 24000 0.35 1.0 0.5 "0.62,0.52,0.48" "*" "Water:0.03"
  layer ConvectiveIce 24000 38000 0.4 0.95 1.5 "0.60,0.62,0.66" "*" "Water:0.04"
  layer Serpentinite 38000 48000 0.6 2.6 3 "0.36,0.44,0.36" "*" "Water:0.02"
  layer RockyCore 48000 71500 0.6 1.8 0.5 "0.44,0.42,0.40"
  printf '\t}\n'
  bsite MracksisRedCaves "TholinField" 2
  bnode 71500 10 30 0 0 20 20 25 skylight 7
  bnode 71500 10 30 200 150 50 30 40
  bnode 71500 10 30 400 350 80 80 55 chamber
  bnode 71500 10 30 600 300 110 25 35 end
  edge 0 1 0.5 0.15; edge 1 2 0.5 0.15; edge 2 3 0.5 0.15
  printf '\t}\n'
  bsite MracksisGlacierVault "Glaciers" 0
  bnode 71500 60 -100 0 0 25 20 20 skylight 8
  bnode 71500 60 -100 250 100 150 160 80 chamber
  edge 0 1 0.4 0.1
  printf '\t}\n'
  field MracksisIceCaves karst "IceFields, Glaciers, TholinField" 2 "8, 40" "400, 1500" "15, 100" "800, 2000" 0.5 0.3 0.5 163
  field MracksisCracks fissure "Maria, LesserMare, Planitia" 1 "8, 50" "800, 4000" "15, 120" "1500, 4000" 0.5 0.25 0.5 164
  ices
  rule Water FrozenVault "" "" 0.05
  ocean 27000 30000 6000 1060 260 "0.06, 0.10, 0.14" '\t\tventChance = 0.1\n'
  printf '}\n'; } | write MPE Mracksis

# Soden, like Sedna: so far out that little ever happened. One system of cracks from an old impact keeps primordial ice
# untouched since the planets formed: a time capsule (the notes: much science for being so remote). Cracks along its
# stripes. [Claude, revisar]
{ head_pack MPE Soden SD 30 "far and frozen, like Sedna: a red tholin skin on volatile-rich primordial ices, cracks from an old impact keeping ice untouched since the planets formed, water ice and a rocky core"
  layer TholinSediments 0 5 0.2 1.2 0.3 "0.62,0.34,0.22"
  iceRegolith 20
  layer VolatileRichIce 20 6000 0.25 0.9 0.2 "0.66,0.62,0.62" "*" "LqdMethane:0.02;Water:0.02"
  layer WaterIce 6000 35000 0.45 0.95 0.3 "0.62,0.60,0.62" "*" "Water:0.04"
  layer RockyCore 35000 61000 0.6 1.8 0.5 "0.44,0.42,0.40"
  printf '\t}\n'
  bsite SodenTimeCapsule "MajorCanyons" 0
  bnode 61000 -20 50 0 0 30 20 60 skylight 7
  bnode 61000 -20 50 300 200 100 20 80
  bnode 61000 -20 50 500 600 160 70 80 chamber
  bnode 61000 -20 50 300 900 220 20 60
  bnode 61000 -20 50 700 1100 250 60 50 chamber
  edge 0 1 0.1 0.1; edge 1 2 0.1 0.1; edge 2 3 0.1 0.1; edge 2 4 0.1 0.1
  printf '\t}\n'
  field SodenStripes fissure "TigerStripes" 1.5 "8, 40" "800, 4000" "15, 120" "1500, 4000" 0.5 0.2 0.5 165
  field SodenCanyons fissure "MajorCanyons, MinorCanyons" 0.8 "8, 40" "800, 4000" "15, 120" "1500, 4000" 0.5 0.2 0.6 166
  ices
  printf '}\n'; } | write MPE Soden

# Crokslev, a centaur: centaurs wake up as comets. Gas bursting out hollowed caverns and left vents; its rings are what
# those outbursts threw off. Voids between the blocks of its rubble piles.
{ head_pack MPE Crokslev CK 128 "a ringed centaur: caverns hollowed by gas outbursts, vents, piles of rubble from them, volatile-rich ice under a dark crust, dirty ice, rock and ice at its heart"
  layer Rubble 0 2000 0.3 1.0 0 "0.50,0.48,0.46" "Rubble, SouthernPile"
  iceRegolith 40
  layer VolatileRichIce 40 6000 0.25 0.9 0.2 "0.56,0.54,0.52" "*" "LqdMethane:0.02;Water:0.02"
  layer DirtyIce 6000 24000 0.35 1.0 0.5 "0.52,0.50,0.47" "*" "Water:0.03;LqdMethane:0.008"
  layer IceRockMix 24000 32500 0.5 1.6 0.3 "0.48,0.46,0.43"
  printf '\t}\n'
  bsite CrokslevOutburstCavern "OriginCrater" 0
  bnode 32500 30 -40 0 0 25 25 25 skylight 10
  bnode 32500 30 -40 80 40 120 35 40
  bnode 32500 30 -40 200 150 260 260 120 chamber
  edge 0 1 0.5 0.15; edge 1 2 0.5 0.15
  printf '\t}\n'
  field CrokslevVents conduit "Fissures, OriginCrater, BigCrater" 2 "15, 40" "500, 1500" "15, 40" "1000, 3000" 0.3 0.3 0.3 167
  field CrokslevRubble rubble "Rubble, SouthernPile" 8 "8, 40" "400, 1500" "10, 80" "500, 1200" 0.5 0.3 0.5 168
  ices
  rocks
  printf '}\n'; } | write MPE Crokslev

# The smallest: one rock each, and one curiosity each (the notes: nothing, or a single cavity).
# Edas, like 433 Eros (Lucas: something like Gilly's on Edas): not a rubble pile but a shard of a stony (ordinary
# chondrite) parent, never melted, cracked through by impacts. Under its dust, rock fractured down to some hundreds of
# metres, then whole chondrite; in it what impacts and its parent left: a sheet of impact melt broken into breccia, and
# lumps where the chondrite's iron-nickel grains are many (chondrites have a tenth of their mass in metal). Its curiosity:
# a gap left between blocks when the impact that made its polar crater shook it. [Claude, revisar]
{ head_pack MPE Edas ED 227 "a shard of stony rock like 433 Eros: dust over cracked chondrite, blocks of impact melt and metal in it, a gap under its polar crater"
  regolith 20
  layer FracturedChondrite 20 600 0.6 2.4 0.3 "0.58,0.52,0.42"
  layer Chondrite 600 2000 0.75 3.2 0.3 "0.54,0.48,0.40"
  printf '\t}\n'
  inclusion EdasMeltBreccia 15 60 700 320 0.35 0.8 3.0 "0.36,0.33,0.30"
  inclusion EdasMetalClast1 -25 -40 1100 180 0.3 0.85 5.5 "0.62,0.58,0.50" "Ore:0.06;MetallicOre:0.05"
  inclusion EdasMetalClast2 40 150 900 140 0.3 0.85 5.5 "0.62,0.58,0.50" "Ore:0.06;MetallicOre:0.05"
  bsite EdasShockGap "PolarCrater" 0
  bnode 2000 80 0 0 0 15 20 10 skylight 5
  bnode 2000 80 0 40 20 40 40 25 chamber
  edge 0 1 0.6 0.2
  printf '\t}\n'
  rocks
  printf '}\n'; } | write MPE Edas

# The small irregular moons past Neidon, like Pluto's Nix and Hydra (Lucas: irregular layers with tholins and other strange
# things, as New Horizons saw on Nix): crystalline water ice with ammonia hydrates, a red stain round a crater, and inside
# what a shard of a collision or a captured comet keeps: primordial ice full of gas, pockets of carbon monoxide ice, lumps
# of organics, veins of ammonia. Their layers follow their shapes in the layer map. Each has one hollow: where a pocket of
# carbon monoxide ice turned to gas, a crevice in a contact neck, a grotto of frost. [Claude, revisar]
{ head_pack MPE Kal KL 102 "a lumpy shard of Havous's icy mantle, like Nix: ring frost on its peaks, a red stain over its lowlands, crystalline ice with ammonia, odd pockets inside, a hollow where one turned to gas"
  layer RingDust 0 20 0.15 0.6 0 "0.86,0.86,0.88" "Peaks" "Water:0.02"
  layer TholinStain 0 25 0.2 1.1 0 "0.66,0.42,0.32" "Lowlands"
  layer CrystallineIce 0 700 0.5 0.95 0 "0.82,0.85,0.88" "*" "Water:0.04;Ammonia:0.01"
  layer HavousFamilyIce 700 2200 0.45 0.9 0 "0.72,0.76,0.80" "*" "Water:0.04"
  layer IceRockMix 2200 3000 0.5 1.4 0 "0.52,0.50,0.48"
  printf '\t}\n'
  inclusion OrganicNodule 20 40 900 260 0.45 0.35 1.3 "0.30,0.22,0.18" "Ore:0.01"
  inclusion CarbonMonoxideIce -35 -120 1400 300 0.5 0.1 1.0 "0.78,0.80,0.84"
  inclusion AmmoniaHydrateVein 5 160 500 200 0.6 0.35 0.95 "0.74,0.72,0.66" "Water:0.03;Ammonia:0.04"
  bsite KalHollow "Lowlands" 0
  bnode 3000 -10 30 0 0 15 20 10 skylight 5
  bnode 3000 -10 30 50 30 50 50 30 chamber
  edge 0 1 0.6 0.2
  printf '\t}\n'
  ices
  printf '}\n'; } | write MPE Kal

{ head_pack MPE KiKi KK 102 "a captured ex-comet of two lobes, like Arrokoth: a red tholin skin, primordial ice full of trapped gas, icy pebbles, a sintered neck where the lobes met with a crevice in it"
  layer TholinStain 0 15 0.2 1.1 0 "0.56,0.34,0.24"
  layer SinteredNeckIce 15 2500 0.55 0.9 0 "0.66,0.62,0.58" "ContactPoint" "Water:0.03"
  layer AmorphousIce 15 1500 0.25 0.6 0 "0.60,0.56,0.54" "*" "Water:0.03;LqdMethane:0.01" "LqdMethane:0.15"
  layer PebbleRubble 1500 5320 0.3 0.55 0 "0.54,0.52,0.50" "*" "Water:0.02"
  printf '\t}\n'
  inclusion CarbonMonoxideIce 10 80 1200 350 0.5 0.1 1.0 "0.78,0.80,0.84"
  inclusion OrganicNodule -20 -60 2600 400 0.45 0.35 1.3 "0.30,0.22,0.18" "Ore:0.01"
  bsite KiKiNeckCrevice "ContactPoint" 0
  bnode 5320 0 0 0 0 15 20 25 skylight 5
  bnode 5320 0 0 60 20 50 20 30
  bnode 5320 0 0 120 30 80 40 25 chamber
  edge 0 1 0.2 0.2; edge 1 2 0.2 0.2
  printf '\t}\n'
  ices
  printf '}\n'; } | write MPE KiKi

{ head_pack MPE Flake FL 99 "a tiny moon bright as new snow, like Hydra: a powder of fresh frost, crystalline ice with ammonia, red tholin grains from Mracksis in its cracks, icy rubble inside, a grotto of frost"
  layer TholinStain 0 300 0.2 1.1 0 "0.62,0.36,0.24" "Cracks"
  layer PowderFrost 0 40 0.05 0.3 0 "0.93,0.95,0.97" "Ice, Poles"
  layer CrystallineIce 0 900 0.5 0.95 0 "0.84,0.86,0.90" "*" "Water:0.04;Ammonia:0.01"
  layer IcyRubble 900 2000 0.3 0.8 0 "0.66,0.66,0.68" "*" "Water:0.03"
  printf '\t}\n'
  inclusion AmmoniaHydrateVein 0 0 600 250 0.6 0.35 0.95 "0.74,0.72,0.66" "Water:0.03;Ammonia:0.04"
  bsite FlakeFrostGrotto "Cracks" 0
  bnode 2000 20 60 0 0 12 20 8 skylight 5
  bnode 2000 20 60 30 20 35 35 22 chamber
  edge 0 1 0.6 0.2
  printf '\t}\n'
  ices
  printf '}\n'; } | write MPE Flake

{ head_pack MPE Lon LN 30 "Soden's lonely moon, like Nix: red tholins over primordial ice, a red halo round its craters, crystalline ice in its fields, strange pockets inside, a rocky heart, a hollow under a crater"
  layer TholinSediments 0 30 0.2 1.2 0.3 "0.62,0.32,0.20" "Mounds, Cracks"
  layer TholinStain 0 120 0.2 1.1 0.3 "0.70,0.44,0.32" "Craters"
  layer CrystallineIce 0 600 0.5 0.95 0.2 "0.80,0.80,0.84" "IceFields" "Water:0.04;Ammonia:0.01"
  iceRegolith 20
  layer AmorphousIce 20 2500 0.25 0.6 0.2 "0.62,0.56,0.54" "*" "Water:0.03;LqdMethane:0.01" "LqdMethane:0.1"
  layer DirtyIce 2500 4200 0.35 1.0 0.3 "0.56,0.52,0.50" "*" "Water:0.03"
  layer RockyCore 4200 5000 0.6 1.8 0.3 "0.44,0.42,0.40"
  printf '\t}\n'
  inclusion CarbonMonoxideIce 30 -100 1500 400 0.5 0.1 1.0 "0.78,0.80,0.84"
  inclusion OrganicNodule -40 70 2200 350 0.45 0.35 1.3 "0.30,0.22,0.18" "Ore:0.01"
  inclusion AmmoniaHydrateVein 10 10 800 300 0.6 0.35 0.95 "0.74,0.72,0.66" "Water:0.03;Ammonia:0.04"
  bsite LonRedHollow "Craters" 0
  bnode 5000 30 -100 0 0 20 20 12 skylight 6
  bnode 5000 30 -100 60 30 60 60 35 chamber
  edge 0 1 0.6 0.2
  printf '\t}\n'
  ices
  printf '}\n'; } | write MPE Lon

# The two comets, Geito and Lint-Mikey (the notes: sublimation pits and small cavities): too small for layers, a rubble
# pile each; a pit where ice turned to gas, a small cavity under it, and on Geito a few gaps between its blocks.
{ head_pack MPE Geito GT 86 "a comet too small for layers: a rubble pile, a pit where its ice turned to gas, gaps between its blocks"
  layer Rubble 0 30000 0.3 1.2 0 "0.56,0.54,0.52"
  printf '\t}\n'
  bsite GeitoSublimationPit "Highlands" 0
  bnode 1000 30 0 0 0 10 20 8 skylight 5
  bnode 1000 30 0 25 15 30 30 18 chamber
  edge 0 1 0.6 0.2
  printf '\t}\n'
  field GeitoGaps rubble "Lowlands, Midlands, Highlands" 2000 "6, 20" "400, 800" "5, 30" "500, 800" 0.5 0.3 0.5 169
  rocks
  printf '}\n'; } | write MPE Geito

{ head_pack MPE LintMikey LM 148 "a comet too small for layers: a rubble pile, a pit where its ice turned to gas"
  layer Rubble 0 30000 0.3 1.2 0 "0.56,0.54,0.52"
  printf '\t}\n'
  bsite LintMikeyPit "Midlands" 0
  bnode 550 0 0 0 0 8 20 6 skylight 5
  bnode 550 0 0 15 10 22 22 14 chamber
  edge 0 1 0.6 0.2
  printf '\t}\n'
  rocks
  printf '}\n'; } | write MPE LintMikey
