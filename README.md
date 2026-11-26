# CaptainValheim

Make your shield your main weapon. Strike, throw, charge, and counterattack with power drawn from your shield's stats and Blocking skill.

![A player striking an enemy with a shield](https://i.ibb.co/zhPT15g1/shieldprimary.gif)

**Shield Strike** — Fight up close with your shield.

![A thrown shield ricocheting between enemies](https://i.ibb.co/bRWn3Vjt/richochetshield.gif)

**Shield Throw** — Hit multiple enemies with a ricocheting shield that returns to you.

![A player charging into enemies with a shield](https://i.ibb.co/ZpmyTscz/shieldbash.gif)

**Shield Charge** — Rush forward to close the distance and push enemies back.

![Repeated blocks building a shield counterattack](https://i.ibb.co/35gghwtd/blockchargemain.gif)

**Block Charge** — Build charges with successful blocks and automatically counterattack when fully charged.

![A shield reflecting a projectile](https://i.ibb.co/67qYbBwY/projectilereflect.gif)

**Projectile Reflection** — Block eligible projectiles to send them back toward your aim.

## Getting started

Install with a mod manager. For multiplayer, install CaptainValheim on the server and all participating clients.

Equip a shield and leave your right hand empty:

| Action | Input |
| --- | --- |
| Shield Strike | Attack |
| Shield Throw | Secondary Attack without blocking |
| Shield Charge | Hold Block + Secondary Attack |

These use your existing key bindings. Block Charge and Projectile Reflection activate while blocking.

Thrown shields return to your inventory and re-equip when your hands remain free. If your inventory is full, the shield drops into the world.

## Configuration

The first launch creates two files in `BepInEx/config`:

- **`sighsorry.CaptainValheim.cfg`** — Server permissions, tooltip display, and pickup settings.
- **`CaptainValheim.yml`** — Enable or tune each shield technique. `Global` applies to all shields; individual shield entries override only the values you specify.

ServerSync synchronizes gameplay settings. Server admins control them while `Lock Configuration` is enabled.

With a **one-handed melee weapon and a shield**, Block Charge and Projectile Reflection are enabled by default. Servers can also enable Shield Charge. Strikes and throws always require an empty right hand.

When Shield Charge is enabled for your equipment, Block + Secondary Attack is reserved for it, even during cooldown or when stamina is too low. Release Block to use the weapon's normal secondary attack.

By default, automatically picked-up weapons stay in your inventory while you use only a shield, including while waiting for a thrown shield to return. Your own identified thrown weapons can still re-equip. Change `Prevent Weapon Auto Equip While Shield Only` to disable this protection.

English and Korean are built in. The package includes `CaptainValheim.English.yml` as a translation template.

## Compatibility

These integrations are optional:

- **Path of Valheiman:** Its available shield attacks and charge take priority where they overlap. A successful PoV projectile reflection prevents a second CaptainValheim reflection. Each mod keeps its own damage and return rules.
- **Armoire:** Thrown shields keep their equipped cosmetic appearance through ricochets and the return flight.
- **FearNoSpear:** Restricts automatic pickup of dropped thrown shields to their thrower. Other players can still pick them up manually.
- **WarfareTweaks:** Lets configured Warfare effects recognize CaptainValheim shield hits.
- **SecondaryAttacks:** Handles other weapon types alongside CaptainValheim.

[Shield techniques and settings](https://github.com/sighsorry1029/CaptainValheim/blob/main/SHIELD_SPECIALS.md) · [Default configuration](https://github.com/sighsorry1029/CaptainValheim/blob/main/Resources/Defaults/CaptainValheim.yml)
