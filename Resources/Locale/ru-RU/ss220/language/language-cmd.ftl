cmd-language-invalid-arguments = Неверное количество аргументов
cmd-language-proto-miss = Не найден прототип языка с id: { $id }
cmd-language-invalid-entity = Не найден энтити с id: { $uid }
cmd-language-entity-uid = [id энтити]
cmd-language-id-list = [id языка]
cmd-language-comp-miss = У энтити отсутсвует LanguageComponent

# Add
cmd-addlanguage-desc = Добавляет язык в LanguageComponent энтити
cmd-addlanguage-help = Использование: addlanguage <entityUid> <languageId> <canSpeak>
cmd-addlanguage-can-speak = [Может говорить]
cmd-addlanguage-can-speak-not-bool = <canSpeak> должно быть true или false
cmd-addlanguage-success-add = Язык успешно добавлен
cmd-addlanguage-already-have = Энтити уже знает этот язык

# Remove
cmd-removelanguage-desc = Удаляет язык из списка собственных языков сущности. Понимание языков от ключей шифрования сохраняется.
cmd-removelanguage-help = Использование: removelanguage <entityId> <languageId>
cmd-removelanguage-success = Язык удален
cmd-removelanguage-fail = Такого языка нет в списке собственных языков сущности

# Clear
cmd-clearlanguages-desc = Удаляет все языки из LanguageComponent энтити
cmd-clearlanguages-help = Использование: clearlanguages <entityId>
cmd-clearlanguages-success = Все языки энтити - удалены
