// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

const CHANGE_TYPES = {
    add: ':newspaper:',
    remove: ':scissors:',
    tweak: ':gear:',
    fix: ':tools:',
};

const MISSING_CHANGELOG = 'Missing :cl: or 🆑 marker.';

function cleanChangelogText(body) {
    return (body ?? '')
        .replaceAll(/<!--CLIgnore-->[\s\S]*?<!--\/CLIgnore-->/gm, '')
        .replaceAll(/<!--[\s\S]*?-->|<!--[\s\S]*/gm, '');
}

function insideCodeFence(prefix) {
    let fence = null;
    for (const line of prefix.split(/\r?\n/)) {
        const match = /^ {0,3}(`{3,}|~{3,})(.*)$/.exec(line);
        if (!match) continue;

        const [, delimiter, remainder] = match;
        if (fence === null) {
            fence = delimiter;
        } else if (delimiter[0] === fence[0] && delimiter.length >= fence.length && !remainder.trim()) {
            fence = null;
        }
    }

    return fence !== null;
}

function readChangelog(body, defaultAuthor, title) {
    const text = cleanChangelogText(body);
    const marker = /:cl:|🆑/u.exec(text);
    if (!marker) return { problem: MISSING_CHANGELOG };

    // The marker must be on its own Markdown line, not in prose or an example.
    const lineStart = text.lastIndexOf('\n', marker.index - 1) + 1;
    const indentation = text.slice(lineStart, marker.index);
    if (!/^ {0,3}$/.test(indentation) || insideCodeFence(text.slice(0, lineStart)))
        return { problem: 'The changelog marker must start a dedicated line outside a code block.' };

    const lines = text.slice(marker.index + marker[0].length).split(/\r?\n/);
    const authorLine = lines.shift().trim();
    if (/-\s*\w+:/.test(authorLine))
        return { problem: 'Changelog entries must start on a new line, after the author.' };

    const names = authorLine.split(',').map(name => name.trim()).filter(Boolean);
    const authors = names.length > 1
        ? `Авторы: ${names.join(', ')}`
        : `Автор: ${names[0] ?? defaultAuthor}`;

    const entries = [];
    let ended = false;
    for (const rawLine of lines) {
        const line = rawLine.trim();
        if (!line) continue;

        if (line === '/:cl:') {
            if (ended) return { problem: 'Repeated closing changelog marker.' };
            ended = true;
            continue;
        }

        // Match the explicit closing marker in both the validator and publisher.
        if (ended) continue;

        const entry = /^-\s*(add|remove|tweak|fix):\s*(\S.*)$/.exec(line);
        if (!entry)
            return { problem: 'Each changelog line must be a non-empty add, remove, tweak or fix bullet.' };

        const [, type, detail] = entry;
        entries.push(`${CHANGE_TYPES[type]} ${detail}`);
    }

    if (entries.length === 0) return { problem: 'No changelog entries.' };

    const infos = entries.join('\n');
    const description = `**${authors}**\n${infos}`;
    // Discord limits are for the rendered embed, including the author and emoji aliases.
    if (title.length > 256)
        return { problem: 'The Discord changelog title exceeds 256 characters.' };
    if (description.length > 4096)
        return { problem: 'The Discord changelog description exceeds 4096 characters.' };

    return { problem: null, authors, infos, description };
}

module.exports = { cleanChangelogText, readChangelog, MISSING_CHANGELOG };
