const fs = require('node:fs/promises');
const path = require('node:path');
const sharp = require('sharp');

async function render(root) {
    for (const entry of await fs.readdir(root, { withFileTypes: true })) {
        const name = path.join(root, entry.name);
        if (entry.isDirectory()) await render(name);
        else if (name.endsWith('.svg'))
            await sharp(name, { density: 192 }).png().toFile(name.replace(/\.svg$/, '.png'));
    }
}

render(path.resolve(__dirname, '../artifacts/diagrams')).catch(error => {
    console.error(error.message);
    process.exitCode = 1;
});
