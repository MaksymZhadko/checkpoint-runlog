"""Build a portable route index from the companion's canonical route packs and public catalogs."""
import argparse
import json
import re
import shutil
from pathlib import Path


def read(path):
    return json.loads(path.read_text(encoding='utf-8-sig'))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--source', required=True, type=Path, help='Native source directory with routes/ and assets/.')
    parser.add_argument('--output', required=True, type=Path, help='Destination web root, e.g. site/dist or companion-src/assets/tracker.')
    options = parser.parse_args()
    source, output = options.source.resolve(), options.output.resolve()
    assets = source / 'assets'
    offline_tracker = output == assets / 'tracker'
    output.mkdir(parents=True, exist_ok=True)
    packs_out = output / 'route-packs'
    packs_out.mkdir(exist_ok=True)
    manifest = {'version': 1, 'packs': [], 'catalogs': {}}

    for pack_file in sorted((source / 'routes').glob('*.json')):
        pack = read(pack_file)
        if not re.fullmatch(r'[a-z0-9_-]+\.json', pack_file.name):
            raise ValueError('Use a URL-safe route pack filename: ' + pack_file.name)
        shutil.copyfile(pack_file, packs_out / pack_file.name)
        manifest['packs'].append({'file': pack_file.name, 'name': pack['Game'], 'appIds': pack['AppIds'], 'flags': len(pack['Flags'])})

    names = {'412020':'Metro Exodus','1449560':'Metro Exodus Enhanced Edition','504230':'Celeste','367520':'Hollow Knight'}
    schemas = assets / 'steam-catalog'
    for catalog in sorted(schemas.glob('*.json')):
        if not catalog.stem.isdecimal():
            continue
        data = read(catalog)
        active = [a for a in data['response']['achievements'] if not a.get('archived')]
        manifest['catalogs'][catalog.stem] = {'name': names.get(catalog.stem, data.get('name', 'Steam app '+catalog.stem)), 'count': len(active)}

    compact = assets / 'goal-catalog'
    index = compact / 'index.json'
    if index.is_file():
        for item in read(index):
            app_id = str(item['appId'])
            if not re.fullmatch(r'[1-9][0-9]{0,9}', app_id):
                raise ValueError('Invalid supplemental app id')
            data = read(compact / (app_id+'.json'))
            if str(data['appId']) != app_id or len(data['achievements']) != item['count']:
                raise ValueError('Goal file disagrees with its index: '+app_id)
            manifest['catalogs'].setdefault(app_id, {'name': item['name'], 'count': item['count'], 'source': 'goal'})

    # The desktop loopback server maps these three paths directly to assets/. Hosted sites need physical copies.
    if not offline_tracker:
        shutil.copytree(schemas, output/'steam-catalog', dirs_exist_ok=True)
        if index.is_file():
            (output/'goal-catalog').mkdir(exist_ok=True)
            shutil.copyfile(index, output/'goal-catalog'/'index.json')
            for item in read(index):
                filename = str(item['appId']) + '.json'
                shutil.copyfile(compact/filename, output/'goal-catalog'/filename)
        shutil.copyfile(assets/'app-names.json', output/'app-names.json')

    shutil.copyfile(assets/'route-directory.json', output/'route-directory.json')
    if (assets/'opportunity-rules.json').is_file():
        shutil.copyfile(assets/'opportunity-rules.json', output/'opportunity-rules.json')
    if (assets/'challenge-presets.json').is_file():
        shutil.copyfile(assets/'challenge-presets.json', output/'challenge-presets.json')
    (output/'route-index.json').write_text(json.dumps(manifest, ensure_ascii=False, separators=(',', ':'))+'\n', encoding='utf-8')


if __name__ == '__main__':
    main()
