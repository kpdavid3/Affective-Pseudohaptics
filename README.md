# Affective Pseudo-Haptics

Mixed Reality hand interaction prototype exploring **texture (rough/smooth)** and **thermal (hot/cold)** pseudo-haptics using visual and procedural audio feedback.

## Overview
- `HandTextureDriver` → contact telemetry + motion effects  
- `HandThermalDriver` → thermal visual shader feedback  
- `HandTextureAudio` / `HandThermalAudio` → procedural friction & thermal sound  
- `SurfaceData` → assign surface type (Hot / Cold / Rough / Smooth / Neutral)

## Configuration
Global tuning parameters are available in `HapticsGlobalData` on the Global Manager gameobject.

## User Testing or Debug Mode

### Tick Debug Mode checkbox on Test Manager script on Global Manager

- **Debug mode** — full condition details on screen; middle button cycles Baseline / Congruent / Incongruent; BACK/NEXT step through trials.
- **User testing mode** — blinded trial codes (A–L + M(Neutral)) for up to 30 participants; BACK/NEXT change condition; middle button changes participant (tap +1, double-tap +10, hold reset).

## Authors
- Kristian Paolo David
- Tyrone Justin Sta Maria
- Mikkel Dominic Gamboa
- Jordan Aiko Deja
