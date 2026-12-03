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

# Slate: a big rocky moon like ours: maria, a volcanic chaos, highlands of anorthosite, ice in the polar cold traps.
{ head_pack OPM Slate SL 95 "a large rocky moon: highland anorthosite, basalt seas with lava tubes, a volcanic chaos, rifts in its valleys, an olivine mantle and an iron core"
  layer PolarIce 8 2000 0.35 0.95 3 "0.70,0.74,0.80" "Poles" "Water:0.04"
  layer ImpactMeltBreccia 8 1500 0.55 2.9 4 "0.34,0.32,0.31" "Dorian Crater, Impact Craters"
  regolith 8
  layer MareBasalt 8 2500 0.6 3.1 4 "0.36,0.35,0.34" "Northern Sea, Southern Sea, Eudae Bay, Robau Bay, Kowgan Archipelago, Northern Islands, Southern Islands"
  layer VolcanicBasalt 8 3000 0.65 3.0 6 "0.30,0.28,0.27" "Orodruin Chaos, Mount Nehelennia"
  layer AnorthositeBreccia 8 8000 0.55 2.8 3 "0.62,0.61,0.58"
  layer Megaregolith 8000 30000 0.65 2.9 3 "0.50,0.49,0.46"
  layer LowerCrust 30000 60000 0.75 3.0 3 "0.45,0.43,0.40"
  layer LithosphericMantle 60000 250000 0.85 3.3 4 "0.44,0.48,0.32"
  layer Asthenosphere 250000 330000 0.6 3.3 3 "0.55,0.30,0.18"
  layer LowerMantle 330000 410000 0.9 3.4 7 "0.42,0.30,0.22"
  layer CoreMantleBoundary 410000 420000 0.95 5.0 10 "0.40,0.20,0.14"
  layer OuterCore 420000 500000 0.5 7.0 2 "0.72,0.40,0.16"
  layer InnerCore 500000 540000 0.98 8.0 1 "0.80,0.62,0.36"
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
  # A geode under a crater's floor: water once moved through the shattered rock and lined a void with crystals; sealed.
  bsite SlateCraterGeode "Impact Craters" 3
  bnode 540000 -30 100 0 0 60 50 35 geode
  printf '\t}\n'
  field SlateLavaTubes lava "Northern Sea, Southern Sea, Eudae Bay, Robau Bay, Orodruin Chaos, Mount Nehelennia" 1.5 "20, 250" "1000, 12000" "15, 120" "1500, 5000" 0.4 0.15 0.5 124
  field SlateRifts fissure "Augustus Valley, Tygoo Valley, Gorgoroth Plateau, Dagorlad Region" 1 "10, 60" "1000, 6000" "20, 150" "1500, 4000" 0.5 0.25 0.5 125
  rocks
  scatter LavaDrips "Subterra/Props/Lavacicle01" ceiling "TubeGallery, TubeChamber, TubeBranch" 0.6 "0.5, 1.5" 1 false
  geodes
  rule Water "" PolarIce 3 ""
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
  field TektoRifts fissure "Polar Rifts" 3 "10, 50" "1000, 5000" "20, 120" "1500, 4000" 0.5 0.2 0.5 127
  ices
  scatter TholinDrifts "Subterra/Props/DustDrift01" floor "TubeGallery, TubeChamber, TubeBranch" 0.5 "0.5, 2" 0.9 false 0.03 0.4 1.5 0.2
  geodes
  rule LqdMethane "" MethaneClathrate 2 ""
  ocean 10000 14000 30000 1050 270 "0.05, 0.10, 0.12" '\t\t// Ammonia keeps it liquid; brinicle-like towers hang from its ceiling. [Claude, revisar]\n\t\ttowerChance = 0.2\n\t\ttowerLength = 200\n'
  printf '}\n'; } | write OPM Tekto

# --- Urlum's moons (about 67 K) ---------------------------------------------------------------------------------------
# Polta: like Ariel: canyons and a labyrinth of graben, plains of ammonia-rich cryolava, maybe a thin ocean left deep down.
{ head_pack OPM Polta PT 67 "an icy moon like Ariel: a labyrinth of rifts, plains of ammonia-rich cryolava, a thick ice shell over a thin ocean, rock below"
  layer AmmoniaIce 20 2000 0.35 0.95 0.8 "0.74,0.74,0.70" "Arsonide Plains, Salcedo Plains, Falkor Plains" "Water:0.03;Ammonia:0.03"
  iceRegolith 20
  shell 20 34000 90000 100000
  layer RockyMantle 100000 190000 0.85 3.0 3 "0.46,0.36,0.26"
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
  field PoltaRifts fissure "Eidilleg Valley, Jareth Labyrinth" 3 "8, 50" "800, 5000" "15, 120" "1500, 4000" 0.5 0.25 0.5 128
  field PoltaConduits conduit "Arsonide Plains, Salcedo Plains, Falkor Plains" 1 "15, 40" "500, 1500" "15, 40" "1000, 3000" 0.3 0.3 0.3 129
  ices
  rule Water "" WaterIce 2 ""
  ocean 75000 85000 5000 1000 255 "0.05, 0.10, 0.16"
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

# Wal: dark and mountainous, like Titania: great rift valleys, a pit chain, a thin ocean left under its ice.
{ head_pack OPM Wal WL 67 "a dark moon like Titania: rift valleys and a pit chain, an icy crust, warm ice over a thin ocean, a rocky mantle and an iron core"
  layer DarkDustCoat 0 4 0.15 1.3 0.5 "0.28,0.26,0.25"
  regolith 10
  layer IcyCrust 10 14000 0.45 1.8 2 "0.56,0.55,0.53" "*" "Water:0.02"
  layer ConvectiveIce 14000 40000 0.4 1.0 1.5 "0.58,0.62,0.66" "*" "Water:0.03"
  layer Serpentinite 40000 55000 0.6 2.6 3 "0.36,0.44,0.36" "*" "Water:0.02"
  layer RockyMantle 55000 300000 0.85 3.0 3 "0.46,0.36,0.26"
  layer OuterCore 300000 335000 0.5 7.0 2 "0.72,0.40,0.16"
  layer InnerCore 335000 370000 0.98 8.0 1 "0.80,0.62,0.36"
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
  field WalRifts fissure "Chronister Valley, Misucat Valley, Boreth Mountains, Gault Mountains, Pandro Mountains" 1.5 "10, 60" "1000, 6000" "20, 150" "1500, 4000" 0.5 0.25 0.5 132
  field WalCatenae lava "Manark Crater Chain" 8 "15, 80" "1000, 6000" "20, 100" "500, 1200" 0.2 0.1 0.2 133
  rocks
  ices
  ocean 30000 36000 4000 1000 255 "0.04, 0.09, 0.14"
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
  field TalCracks fissure "Dunrana Region, Sigley Region" 8 "5, 30" "400, 2000" "10, 80" "800, 2000" 0.4 0.3 0.5 134
  rocks
  geodes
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
  bnode 286000 -30 10 0 0 20 20 20 skylight 5
  bnode 286000 -30 10 150 60 60 40 25 chamber
  edge 0 1 0.3 0.1
  printf '\t}\n'
  field ThatmoConduits conduit "Kadavo Plains, Dathomir Plains, Chuchito Plains" 1 "15, 40" "500, 1500" "15, 40" "1000, 3000" 0.3 0.3 0.3 135
  field ThatmoHills fissure "Bardotta Hills, Serenno Hills, Onderon Hills, Rhat Highlands" 1.5 "8, 50" "800, 4000" "15, 120" "1500, 4000" 0.5 0.25 0.5 136
  ices
  ocean 20000 30000 20000 1030 255 "0.04, 0.09, 0.14" '\t\ttowerChance = 0.2\n\t\ttowerLength = 150\n'
  printf '}\n'; } | write OPM Thatmo

# Nissee: small and dark, like Nereid; one huge crater shattered it deep.
{ head_pack OPM Nissee NS 52 "a small dark icy moon like Nereid: a dark dust coat, ice breccia under its craters, fractured and dirty ice, a rocky core"
  layer DarkDustCoat 0 5 0.15 1.3 0.5 "0.30,0.28,0.27"
  layer IcyBreccia 50 3000 0.4 1.1 0.5 "0.50,0.50,0.52" "Maximus Crater, Companion Craters, Young Craters"
  iceRegolith 50
  layer FracturedIce 50 5000 0.3 0.8 0.5 "0.54,0.52,0.50" "*" "Water:0.02"
  layer DirtyIce 5000 22000 0.35 1.0 0.5 "0.50,0.48,0.46" "*" "Water:0.02"
  layer RockyCore 22000 30000 0.6 1.8 0.3 "0.44,0.42,0.40"
  printf '\t}\n'
  bsite NisseeMaximusVault "Maximus Crater" 1
  bnode 30000 0 0 0 0 30 20 15 skylight 7
  bnode 30000 0 0 300 100 400 90 60 chamber
  edge 0 1 0.4 0.15
  printf '\t}\n'
  field NisseeVoids rubble "Maximus Crater, Companion Craters, Ancient Craters, Young Craters, Poles, Valerian Region" 8 "8, 40" "400, 1500" "20, 150" "800, 2000" 0.5 0.3 0.6 137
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
{ head_pack MPE Vant VT 179 "a small world like Vesta, melted and sorted early: a basaltic (eucrite) crust, a diogenite lower crust, an olivine mantle and an iron core"
  layer MudcanoMud 0 300 0.2 1.8 2 "0.42,0.36,0.30" "Mudcano" "Water:0.02"
  regolith 20
  layer EucriteBasalt 20 8000 0.6 3.0 4 "0.40,0.38,0.36"
  layer DiogeniteLowerCrust 8000 20000 0.7 3.3 4 "0.50,0.48,0.38"
  layer LithosphericMantle 20000 48000 0.85 3.3 4 "0.44,0.48,0.32"
  layer IronCore 48000 69000 0.95 7.0 1.5 "0.62,0.42,0.22"
  foot; } | write MPE Vant

{ head_pack MPE Zore ZR 161 "a metal-rich world, a core stripped of most of its mantle: its lowlands bare metal, a thin rocky remnant elsewhere"
  layer MetalPlains 0 3000 0.85 7.2 1 "0.62,0.60,0.56" "MetalLowlands" "Ore:0.06;MetallicOre:0.05"
  regolith 10
  layer Megaregolith 10 2000 0.45 2.6 2 "0.48,0.46,0.44"
  layer LithosphericMantle 2000 6000 0.85 3.3 3 "0.44,0.48,0.32"
  layer IronCore 6000 34500 0.95 7.2 1 "0.62,0.42,0.22" "*" "Ore:0.04;MetallicOre:0.03"
  foot; } | write MPE Zore

{ head_pack MPE Ervo EV2 81 "a cold world of glaciers and frozen oxygen lakes over an icy crust and rock"
  layer OxygenIce 0 200 0.1 1.4 0.3 "0.72,0.78,0.86" "OxygenLakes"
  layer WaterIce 0 2000 0.45 0.95 0.5 "0.64,0.68,0.72" "Glaciers, IceFields, RoughGlacierField, SmoothGlacierField, MinorGlacierField, Poles" "Water:0.05"
  regolith 15
  layer IcyCrust 15 60000 0.45 1.8 1 "0.56,0.55,0.53" "*" "Water:0.02"
  layer RockyMantle 60000 160000 0.85 3.0 3 "0.46,0.36,0.26"
  layer IronCore 160000 192000 0.95 5.0 1.5 "0.62,0.42,0.22"
  foot; } | write MPE Ervo

{ head_pack MPE Archae AR 81 "Ervo's moon: a fractured icy crust cut by a great canyon, rock and ice mixed below, a rocky core"
  layer WaterIce 0 500 0.45 0.95 0.5 "0.64,0.68,0.72" "LoneGlacier"
  iceRegolith 20
  layer FracturedIce 20 4000 0.3 0.8 0.5 "0.62,0.62,0.62" "*" "Water:0.02"
  layer IcyCrust 4000 25000 0.45 1.8 1 "0.56,0.55,0.53" "*" "Water:0.02"
  layer IceRockMix 25000 35000 0.5 1.8 0.5 "0.50,0.48,0.45"
  layer RockyCore 35000 55000 0.6 2.4 1 "0.44,0.42,0.40"
  foot; } | write MPE Archae

{ head_pack MPE Havous HV 102 "glaciers and ice fields over an icy crust, a rocky mantle and an iron core"
  layer WaterIce 0 1500 0.45 0.95 0.5 "0.64,0.68,0.72" "Glaciers, IceFields, Poles" "Water:0.05"
  regolith 15
  layer IcyCrust 15 40000 0.45 1.8 1 "0.56,0.55,0.53" "*" "Water:0.02"
  layer RockyMantle 40000 100000 0.85 3.0 3 "0.46,0.36,0.26"
  layer IronCore 100000 116666 0.95 5.0 1.5 "0.62,0.42,0.22"
  foot; } | write MPE Havous

{ head_pack MPE Mracksis MR 99 "red with tholins: tholin plains and ice fields on a fractured crust, dirty ice, rock and ice, a rocky core"
  layer TholinSediments 0 200 0.2 1.2 1 "0.60,0.30,0.18" "TholinField, Maria, LesserMare"
  layer WaterIce 0 800 0.45 0.95 0.5 "0.70,0.62,0.60" "IceFields, Glaciers" "Water:0.05"
  iceRegolith 20
  layer FracturedIce 20 5000 0.3 0.8 0.5 "0.66,0.58,0.56" "*" "Water:0.03"
  layer DirtyIce 5000 42000 0.35 1.0 0.5 "0.62,0.52,0.48" "*" "Water:0.03"
  layer IceRockMix 42000 52000 0.5 1.6 0.5 "0.52,0.46,0.42"
  layer RockyCore 52000 71500 0.6 1.8 0.5 "0.44,0.42,0.40"
  foot; } | write MPE Mracksis

{ head_pack MPE Soden SD 30 "far and frozen, like Sedna: a red tholin skin on volatile-rich primordial ices, water ice and a rocky core"
  layer TholinSediments 0 5 0.2 1.2 0.3 "0.62,0.34,0.22"
  iceRegolith 20
  layer VolatileRichIce 20 6000 0.25 0.9 0.2 "0.66,0.62,0.62" "*" "LqdMethane:0.02;Water:0.02"
  layer WaterIce 6000 35000 0.45 0.95 0.3 "0.62,0.60,0.62" "*" "Water:0.04"
  layer RockyCore 35000 61000 0.6 1.8 0.5 "0.44,0.42,0.40"
  foot; } | write MPE Soden

{ head_pack MPE Crokslev CK 128 "a ringed centaur: piles of rubble from its outbursts, volatile-rich ice under a dark crust, dirty ice, rock and ice at its heart"
  layer Rubble 0 2000 0.3 1.0 0 "0.50,0.48,0.46" "Rubble, SouthernPile"
  iceRegolith 40
  layer VolatileRichIce 40 6000 0.25 0.9 0.2 "0.56,0.54,0.52" "*" "LqdMethane:0.02;Water:0.02"
  layer DirtyIce 6000 24000 0.35 1.0 0.5 "0.52,0.50,0.47" "*" "Water:0.03;LqdMethane:0.008"
  layer IceRockMix 24000 32500 0.5 1.6 0.3 "0.48,0.46,0.43"
  foot; } | write MPE Crokslev

# The smallest: one rock each (too small to have layers).
# Edas, like 433 Eros (Lucas: something like Gilly's on Edas): not a rubble pile but a shard of a stony (ordinary
# chondrite) parent, never melted, cracked through by impacts. Under its dust, rock fractured down to some hundreds of
# metres, then whole chondrite; in it what impacts and its parent left: a sheet of impact melt broken into breccia, and
# lumps where the chondrite's iron-nickel grains are many (chondrites have a tenth of their mass in metal). [Claude, revisar]
{ head_pack MPE Edas ED 227 "a shard of stony rock like 433 Eros: dust over cracked chondrite, blocks of impact melt and metal in it"
  regolith 20
  layer FracturedChondrite 20 600 0.6 2.4 0.3 "0.58,0.52,0.42"
  layer Chondrite 600 2000 0.75 3.2 0.3 "0.54,0.48,0.40"
  printf '\t}\n'
  inclusion EdasMeltBreccia 15 60 700 320 0.35 0.8 3.0 "0.36,0.33,0.30"
  inclusion EdasMetalClast1 -25 -40 1100 180 0.3 0.85 5.5 "0.62,0.58,0.50" "Ore:0.06;MetallicOre:0.05"
  inclusion EdasMetalClast2 40 150 900 140 0.3 0.85 5.5 "0.62,0.58,0.50" "Ore:0.06;MetallicOre:0.05"
  printf '}\n'; } | write MPE Edas

for small in "Geito GT 86 Rubble" "Kal KL 102 Rubble" "KiKi KK 102 Rubble" "LintMikey LM 148 Rubble" \
             "Flake FL 99 DirtyIce" "Lon LN 30 DirtyIce"; do
  read -r body prefix temp rock <<<"$small"
  { head_pack MPE "$body" "$prefix" "$temp" "a body too small for layers: $( [ "$rock" = Rubble ] && echo "a rubble pile" || echo "a lump of dirty ice")"
    if [ "$rock" = Rubble ]; then layer Rubble 0 30000 0.3 1.2 0 "0.56,0.54,0.52"; else layer DirtyIce 0 30000 0.35 1.0 0.5 "0.60,0.58,0.55" "*" "Water:0.03"; fi
    foot; } | write MPE "$body"
done
