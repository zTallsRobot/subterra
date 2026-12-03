#!/usr/bin/env bash
# The interiors of the gas and ice giants (Lucas: "the gas giants' interiors as layers"): no terrain, so only their layers,
# for the layer map (GasGiantLayers). Depths as shares of the radius, after Jupiter, Saturn, Uranus and Neptune. [Claude, revisar]
set -euo pipefail
cd "$(dirname "$0")/.."
source tools/body-cfg-lib.sh
giant() { # folder needs body prefix temp comment
  local out="GameData/Subterra/Bodies/$1/$3.cfg"; mkdir -p "$(dirname "$out")"
  local head="SUBTERRA_BODY"; [ -n "$2" ] && head="SUBTERRA_BODY:NEEDS[$2]"
  printf '// Subterra: the interior of %s (%s): layers only, for the layer map.\n%s\n{\n\tbody = %s\n\tidPrefix = %s\n\tGEOTHERM\n\t{\n\t\tsurfaceMeanTemp = %s\n\t}\n\tSTRATA\n\t{\n' "$3" "$6" "$head" "$3" "$4" "$5" > "$out"
  cat >> "$out"; printf '\t}\n}\n' >> "$out"; echo "wrote $out"; }
{ layer CloudDecks 0 60000 0.1 0.001 1.5 "0.45,0.60,0.35"
  layer MolecularHydrogen 60000 1150000 0.1 0.3 3 "0.55,0.55,0.62"
  layer HeliumRain 1150000 1350000 0.2 0.8 3 "0.62,0.64,0.56"
  layer MetallicHydrogen 1350000 4000000 0.3 1.5 3 "0.50,0.55,0.75"
  layer DiluteCore 4000000 5400000 0.5 3.0 3 "0.60,0.45,0.35"
  layer RockIceCore 5400000 6000000 0.9 8.0 1 "0.50,0.40,0.32"; } | giant GasGiants "" Jool JL 128 "a gas giant like Jupiter"
{ layer CloudDecks 0 60000 0.1 0.001 1.5 "0.70,0.62,0.45"
  layer MolecularHydrogen 60000 2600000 0.1 0.3 3 "0.60,0.58,0.55"
  layer HeliumRain 2600000 2900000 0.2 0.8 3 "0.66,0.64,0.58"
  layer MetallicHydrogen 2900000 4500000 0.3 1.5 3 "0.52,0.55,0.72"
  layer DiluteCore 4500000 5000000 0.5 3.0 3 "0.60,0.45,0.35"
  layer RockIceCore 5000000 5300000 0.9 8.0 1 "0.50,0.40,0.32"; } | giant OPM OPM Sarnus SR 95 "a gas giant like Saturn"
{ layer IceGiantAtmosphere 0 450000 0.1 0.2 2 "0.45,0.65,0.70"
  layer IonicWaterOcean 450000 850000 0.3 1.6 4 "0.35,0.45,0.70"
  layer DiamondRain 850000 1000000 0.35 2.0 4 "0.62,0.66,0.78"
  layer SuperionicIce 1000000 1650000 0.5 2.5 4 "0.40,0.42,0.62"
  layer RockyCore 1650000 2177000 0.9 6.0 1 "0.45,0.40,0.35"; } | giant OPM OPM Urlum UR 67 "an ice giant like Uranus"
{ layer IceGiantAtmosphere 0 430000 0.1 0.2 2 "0.35,0.45,0.85"
  layer IonicWaterOcean 430000 760000 0.3 1.6 4 "0.30,0.40,0.75"
  layer DiamondRain 760000 900000 0.35 2.0 4 "0.60,0.64,0.80"
  layer SuperionicIce 900000 1620000 0.5 2.5 4 "0.38,0.40,0.65"
  layer RockyCore 1620000 2145000 0.9 6.0 1 "0.45,0.40,0.35"; } | giant OPM OPM Neidon ND 52 "an ice giant like Neptune"
