# Changelog

## 0.2.0

- Mostly-Tame Mimic is back, off by default: turn it on with `[Mostly-Tame Mimic] Enabled`. Each Mimic holds a temporary copy of a random item you own. The copies change every 15 seconds and favor common items.
- New settings: `ScrambleSeconds` (15), `Spikiness` (0.8), one weight per tier (white 0.8, green 0.2, red 0.1, boss 0.05, lunar 0.05, any other tier 0) and `Exclude`.
- `Exclude` by default lists consumables and their used-up versions, items that summon allies or drones, keys, and hand-in quest items. An item the game marks as used up is never copied, even if it's missing from the list.
- When it's off, Mimic never drops, and Mimics already held do nothing.
- Turrets and minions that copy their owner's items don't get Mimics.
- If TinkersSatchel brings back its own Mimic, this one switches itself off.

## 0.1.0

- Artifact of Reconfiguration is back: 3 equipment slots, equipment used up instead of recharging, more equipment barrels.
- Only players' equipment is used up. Equipment Drones keep theirs, and equipment that changes on use still changes.
- The Totem of Sacrifice is used up when you place it, not on the first press that starts placing it.
- No extra barrels on stages the game gives no chests or barrels, such as the Bazaar.
- Under Sacrifice, an extra multishop the game won't allow becomes an equipment barrel, and an extra Sacrifice won't allow at all is skipped instead of retried.
- Extra barrels and multishops are priced like the game's own, scaled by difficulty once.
- A hidden item adds the extra equipment slots, so the banned Functional Coupler isn't needed.
- Art loads from the installed TinkersSatchel at runtime.
