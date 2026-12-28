# © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

ent-ActionVampireFeed = Поглощение
    .desc = Захватите живую жертву. До 25 ед. крови за 3,5 сек.; автоматическая остановка при 60% крови жертвы. Повторное применение разрешает один опасный глоток. Пакеты и ёмкости восполняют 20% поглощённого объёма.
ent-ActionVampireHypnosis = Гипноз
    .desc = Обездвиживает и лишает голоса живых существ в радиусе 2 тайлов на 20 секунд. Стоимость: 25 ед. крови. На каинитов не действует.
vampire-role-name = Вампир
vampire-pref-objective = Выжить и покинуть станцию, не раскрыв Маскарад.
vampire-council = Совет теней
vampire-alert-name = Филактерия крови
vampire-alert-desc = Запас крови. Ниже 160 единиц наступает голод; при истощении вы начнёте умирать.
vampire-alert-amount = Запас крови: [color=#800000]{ $current } / { $max }[/color].
vampire-feed-start = Вы впились в жертву. Отпустите её или повторно нажмите способность, чтобы остановиться.
vampire-feed-dangerous-start = Жертва уже опасно обескровлена. Вы осознанно сделаете ещё один глоток.
vampire-feed-victim-start = Чьи-то клыки вонзились в вашу плоть, вытягивая кровь!
vampire-feed-dangerous-stop = Опасная кровопотеря! Вы остановились. Повторное применение позволит сделать ещё один глоток.
vampire-feed-success = Вы поглотили { $amount } ед. крови.
vampire-feed-rejected = Эта кровь не утоляет ваш голод.
vampire-feed-victim-success = Вы чувствуете, как из вас вытягивают кровь.
vampire-feed-stopped = Вы прекратили поглощение крови.
vampire-feed-victim-stop = Вас перестали кусать.
vampire-feed-victim-dangerous = Вы потеряли опасное количество крови. Клыки отстранились.
ent-VampireEscapeObjective = Сохраните Маскарад и покиньте станцию живым.
    .desc = Эвакуируйтесь, не раскрыв существование каинитов.
vampire-holywater = Святая вода заставляет вас извергнуть кровь!
vampire-admin-grant = Сделать вампиром
vampire-admin-grant-desc = Выдать выбранному персонажу роль вампира, не выбирая других персонажей.
vampire-admin-remove = Снять проклятие вампира
vampire-admin-remove-desc = Удалить роль, связанные способности и цели, не затрагивая другие роли.
vampire-admin-ineligible = Для выдачи роли нужно совместимое живое тело с подключённым сознанием без уже наложенного проклятия вампира.
vampire-report-role = участник Маскарада
vampire-report-vampire = { $name } (вампир)

ent-ActionVampireBook = Филактерия
    .desc = Запас крови, голод и состояние способностей.
vampire-briefing = Вы стали вампиром. Откройте "Филактерию", найдите кровь и сохраните Маскарад. Ваша цель: выжить и покинуть станцию. Другие вампиры не обязаны быть вашими союзниками.
vampire-hunger-warning = Жажда крови ослабляет вас.
vampire-book-title = Филактерия
vampire-book-blood = Кровь: { $blood } / { $capacity } ед.
vampire-book-loading = Получение состояния филактерии…
vampire-book-hunger-normal = Состояние: жажда под контролем
vampire-book-hunger-low = Состояние: голод (замедление)
vampire-book-hunger-empty = Состояние: истощение (прямой урон)
vampire-book-drain = Расход: 25 ед. крови в минуту; голод ниже 160.
vampire-book-abilities = Способности
vampire-book-feed = Поглощение
vampire-book-hypnosis = Гипноз
vampire-book-ready = Готово
vampire-book-feeding = Поглощение в процессе
vampire-book-no-prey = Нужны место и подходящая кровь
vampire-book-no-blood = Недостаточно крови
vampire-book-cooldown = Перезарядка: { $seconds } с
vampire-book-masquerade = Маскарад: скрывайте проклятие от смертных. Выживите и покиньте станцию.

vampire-book-neophyte = Неофит
vampire-book-path-locked = Пути Каина пока недоступны.
vampire-book-knowledge-locked = Знания пока недоступны.
vampire-book-ghouls-locked = Неофит не может создавать гулей.
