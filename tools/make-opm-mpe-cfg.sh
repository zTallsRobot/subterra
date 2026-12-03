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
# OPM: Sarnus's moons (about 95 K)
# ---------------------------------------------------------------------------------------------------------------------
{ head_pack OPM Hale HL 95 "a 6 km moonlet in Sarnus's rings, a pile of icy rubble"
  layer Rubble 0 6000 0.3 1.0 0 "0.62,0.62,0.64"
  foot; } | write OPM Hale

{ head_pack OPM Ovok OV 95 "a 26 km egg of ice: a crust shattered by impacts, compacted dirty ice inside, rock and ice mixed at its heart"
  iceRegolith 150
  layer FracturedIce 150 4000 0.3 0.8 0.5 "0.66,0.66,0.66"
  layer DirtyIce 4000 20000 0.35 1.0 0.5 "0.60,0.58,0.55"
  layer IceRockMix 20000 26000 0.5 1.6 0.3 "0.50,0.48,0.45"
  foot; } | write OPM Ovok

{ head_pack OPM Slate SL 95 "a large rocky moon: an anorthosite highland crust, basalt seas, an olivine mantle and an iron core"
  regolith 8
  # The seas and bays are old lava plains (maria), the chaos a younger volcanic field.
  layer MareBasalt 8 2500 0.6 3.1 4 "0.36,0.35,0.34" "Northern Sea, Southern Sea, Eudae Bay, Robau Bay, Kowgan Archipelago, Northern Islands, Southern Islands"
  layer VolcanicBasalt 8 3000 0.65 3.0 6 "0.30,0.28,0.27" "Orodruin Chaos, Mount Nehelennia"
  layer AnorthositeBreccia 8 30000 0.55 2.8 3 "0.62,0.61,0.58"
  layer LowerCrust 30000 60000 0.75 3.0 3 "0.45,0.43,0.40"
  layer LithosphericMantle 60000 250000 0.85 3.3 4 "0.44,0.48,0.32"
  layer Asthenosphere 250000 330000 0.6 3.3 3 "0.55,0.30,0.18"
  layer LowerMantle 330000 420000 0.9 3.4 7 "0.42,0.30,0.22"
  layer OuterCore 420000 500000 0.5 7.0 2 "0.72,0.40,0.16"
  layer InnerCore 500000 540000 0.98 8.0 1 "0.80,0.62,0.36"
  foot; } | write OPM Slate

{ head_pack OPM Tekto TK 95 "a hazy moon like Titan: organic dust and hydrocarbon lakes on an ice shell over rock"
  # Lakes and seas of liquid methane and ethane over sediments; organic (tholin) dust everywhere else.
  layer HydrocarbonSediments 0 400 0.25 1.1 1 "0.32,0.28,0.18" "Twin Lakes, Medikohl Lake, Antenor Lake, Vexxus Lake, Silisko Sea, Inland Lagoons" "LqdMethane:0.03"
  layer TholinSediments 0 60 0.2 1.2 1 "0.55,0.40,0.22"
  layer IceShell 60 70000 0.45 0.95 0.6 "0.66,0.68,0.70" "*" "Water:0.04;LqdMethane:0.005"
  layer RockyMantle 70000 230000 0.85 3.0 3 "0.46,0.36,0.26"
  layer IronCore 230000 280000 0.95 5.0 1.5 "0.62,0.42,0.22"
  foot; } | write OPM Tekto

# ---------------------------------------------------------------------------------------------------------------------
# OPM: Urlum's moons (about 67 K)
# ---------------------------------------------------------------------------------------------------------------------
{ head_pack OPM Polta PT 67 "an icy moon: a thick water-ice crust over a rocky mantle"
  iceRegolith 20
  layer WaterIce 20 90000 0.45 0.95 0.5 "0.64,0.68,0.72" "*" "Water:0.04"
  layer RockyMantle 90000 190000 0.85 3.0 3 "0.46,0.36,0.26"
  layer IronCore 190000 220000 0.95 5.0 1.5 "0.62,0.42,0.22"
  foot; } | write OPM Polta

{ head_pack OPM Priax PX 67 "a small icy moon: a fractured crust, dirty ice and a rocky core"
  iceRegolith 30
  layer FracturedIce 30 8000 0.3 0.8 0.5 "0.66,0.66,0.66" "*" "Water:0.03"
  layer DirtyIce 8000 50000 0.35 1.0 0.5 "0.60,0.58,0.55" "*" "Water:0.03"
  layer IceRockMix 50000 60000 0.5 1.6 0.3 "0.50,0.48,0.45"
  layer RockyCore 60000 74000 0.6 1.8 0.3 "0.44,0.42,0.40"
  foot; } | write OPM Priax

{ head_pack OPM Wal WL 67 "a dark moon of mountains and valleys: an icy crust over a rocky mantle and an iron core"
  regolith 10
  layer IcyCrust 10 40000 0.45 1.8 2 "0.56,0.55,0.53" "*" "Water:0.02"
  layer RockyMantle 40000 300000 0.85 3.0 3 "0.46,0.36,0.26"
  layer IronCore 300000 370000 0.95 5.0 1.5 "0.62,0.42,0.22"
  foot; } | write OPM Wal

# Tal (Lucas: by OPM it is rich in metal ores and shines like metal; OPM: its albedo says metal, ice or both): the
# shard of a dead world's iron core, as 16 Psyche may be, gathered with ice out here. Glittering dust of metal and rock
# under frost; a breccia of metal and basalt (a mesosiderite) from when it was knocked about; the iron-nickel itself;
# pockets of pallasite (olivine crystals set in the metal, from where core and mantle met). [Claude, revisar]
{ head_pack OPM Tal TL 67 "a 22 km shard of iron core like 16 Psyche: frosted metal dust, a metal-and-rock breccia, iron-nickel with pockets of pallasite"
  layer MetalRegolith 0 30 0.3 2.8 1 "0.66,0.66,0.68" "*" "Water:0.01"
  layer Mesosiderite 30 4000 0.8 4.8 1 "0.56,0.54,0.52"
  layer IronNickel 4000 22000 0.92 6.8 0.5 "0.70,0.68,0.66"
  printf '\t}\n'
  inclusion TalPallasite1 30 -60 6000 1600 0.3 0.85 4.8 "0.60,0.62,0.34" "Ore:0.05;MetallicOre:0.08"
  inclusion TalPallasite2 -40 100 9000 1200 0.3 0.85 4.8 "0.60,0.62,0.34" "Ore:0.05;MetallicOre:0.08"
  printf '}\n'; } | write OPM Tal

# ---------------------------------------------------------------------------------------------------------------------
# OPM: Neidon's moons (about 52 K) and Plock with Karen (about 47 K)
# ---------------------------------------------------------------------------------------------------------------------
{ head_pack OPM Thatmo TH 52 "a moon like Triton: plains of frozen nitrogen on a water-ice crust over rock"
  layer NitrogenIce 0 800 0.15 1.0 0.5 "0.82,0.78,0.72" "Kadavo Plains, Dathomir Plains, Chuchito Plains"
  iceRegolith 20
  layer IcyCrust 20 120000 0.45 1.8 1 "0.62,0.60,0.58" "*" "Water:0.03"
  layer RockyMantle 120000 250000 0.85 3.0 3 "0.46,0.36,0.26"
  layer IronCore 250000 286000 0.95 5.0 1.5 "0.62,0.42,0.22"
  foot; } | write OPM Thatmo

{ head_pack OPM Nissee NS 52 "a small dark icy moon: a fractured crust over dirty ice and a rocky core"
  iceRegolith 50
  layer FracturedIce 50 5000 0.3 0.8 0.5 "0.54,0.52,0.50" "*" "Water:0.02"
  layer DirtyIce 5000 22000 0.35 1.0 0.5 "0.50,0.48,0.46" "*" "Water:0.02"
  layer RockyCore 22000 30000 0.6 1.8 0.3 "0.44,0.42,0.40"
  foot; } | write OPM Nissee

{ head_pack OPM Plock PL 47 "a dwarf planet like Pluto: a basin of nitrogen ice, dark tholin plains, a water-ice mantle over a big rocky core"
  # Celestis Basin is the nitrogen glacier (as Sputnik Planitia); the dark regions are tholin-coated (as Cthulhu).
  layer NitrogenIce 0 4000 0.15 1.0 0.5 "0.86,0.82,0.76" "Celestis Basin"
  layer TholinSediments 0 30 0.2 1.2 1 "0.42,0.26,0.16" "Sateda Region, Geelan Region, Abydos Region, Nexis Region"
  iceRegolith 15
  layer WaterIce 15 80000 0.45 0.95 0.5 "0.64,0.68,0.72" "*" "Water:0.04"
  layer RockyCore 80000 189000 0.6 2.5 1 "0.44,0.42,0.40"
  foot; } | write OPM Plock

{ head_pack OPM Karen KR 47 "Plock's big moon, like Charon: water ice over a rocky core"
  iceRegolith 20
  layer WaterIce 20 40000 0.45 0.95 0.5 "0.64,0.68,0.72" "*" "Water:0.04"
  layer RockyCore 40000 85050 0.6 2.4 1 "0.44,0.42,0.40"
  foot; } | write OPM Karen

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
