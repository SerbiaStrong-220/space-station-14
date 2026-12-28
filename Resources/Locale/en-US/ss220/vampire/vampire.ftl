# © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

ent-ActionVampireFeed = Feed
    .desc = Grab a living victim. Draw up to 25 units every 3.5 s, stopping at 60% of their blood. Use again to allow one dangerous sip. Blood packs and containers replenish 20% of the consumed amount.
ent-ActionVampireHypnosis = Hypnosis
    .desc = Paralyzes and silences living creatures within 2 tiles for 20 seconds. Costs 25 blood. Does not affect Cainites.
vampire-role-name = Vampire
vampire-pref-objective = Survive and escape without breaking the Masquerade.
vampire-council = Council of Shadows
vampire-alert-name = Blood phylactery
vampire-alert-desc = Your blood reserve. Hunger begins below 160 units; an empty phylactery can kill you.
vampire-alert-amount = Your blood: [color=#800000]{ $current } / { $max }[/color].
vampire-feed-start = You sink your fangs in. Release your prey or use Feed again to stop.
vampire-feed-dangerous-start = Your prey has dangerously low blood. You will deliberately take just one more sip.
vampire-feed-victim-start = Fangs pierce your flesh and begin drawing blood!
vampire-feed-dangerous-stop = Dangerous blood loss! You stopped. Use Feed again to take one more sip.
vampire-feed-success = You drew { $amount } units of blood.
vampire-feed-rejected = This blood does not sate your hunger.
vampire-feed-victim-success = You feel blood being drawn from your body.
vampire-feed-stopped = You stop feeding.
vampire-feed-victim-stop = The fangs withdraw.
vampire-feed-victim-dangerous = You have lost a dangerous amount of blood. The fangs withdraw.
ent-VampireEscapeObjective = Keep the Masquerade and escape alive.
    .desc = Leave the station without revealing the existence of the Cainites.
vampire-holywater = Holy water makes you retch blood!
vampire-admin-grant = Make Vampire
vampire-admin-grant-desc = Grant the vampire role to this character without selecting other players.
vampire-admin-remove = Remove Vampire Curse
vampire-admin-remove-desc = Remove this role, its powers and objectives, preserving unrelated roles.
vampire-admin-ineligible = This character needs a compatible living body and an active mind without an existing vampire curse.
vampire-report-role = participant in the Masquerade
vampire-report-vampire = { $name } (vampire)

ent-ActionVampireBook = Phylactery
    .desc = Check your blood reserve, hunger and abilities.
vampire-briefing = You are a vampire. Open your phylactery, find blood and maintain the Masquerade. Survive and escape the station. Other vampires are not necessarily allies.
vampire-hunger-warning = Blood hunger weakens you.
vampire-book-title = Phylactery
vampire-book-blood = Blood: { $blood } / { $capacity } units
vampire-book-loading = Receiving phylactery state…
vampire-book-hunger-normal = State: thirst under control
vampire-book-hunger-low = State: hungry (slowed)
vampire-book-hunger-empty = State: depleted (direct damage)
vampire-book-drain = Drain: 25 blood per minute; hunger below 160.
vampire-book-abilities = Abilities
vampire-book-feed = Feed
vampire-book-hypnosis = Hypnosis
vampire-book-ready = Ready
vampire-book-feeding = Feeding in progress
vampire-book-no-prey = Need capacity and suitable blood
vampire-book-no-blood = Not enough blood
vampire-book-cooldown = Cooldown: { $seconds } s
vampire-book-masquerade = Masquerade: conceal the curse from mortals. Survive and escape.

vampire-book-neophyte = Neophyte
vampire-book-path-locked = Paths of Cain are not available yet.
vampire-book-knowledge-locked = Knowledge is not available yet.
vampire-book-ghouls-locked = A neophyte cannot create ghouls.
