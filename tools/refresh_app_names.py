"""Rebuild a local AppID-to-title lookup from jsnli's public Steam Store snapshots."""
import json
from pathlib import Path
from urllib.request import urlopen

def main():
    assets = Path(__file__).resolve().parents[1]/'companion-src/assets'
    names={}
    for kind in ('games','software','dlc'):
        url='https://raw.githubusercontent.com/jsnli/steamappidlist/master/data/'+kind+'_appid.json'
        with urlopen(url,timeout=60) as response:
            for row in json.load(response):
                if isinstance(row.get('appid'),int) and isinstance(row.get('name'),str) and row['name'].strip():
                    names[str(row['appid'])]=row['name']
    if len(names)<10000:
        raise ValueError('The Steam title index is incomplete.')
    for row in json.loads((assets/'goal-catalog/index.json').read_text(encoding='utf-8')):
        names[row['appId']]=row['name']
    target=assets/'app-names.json'
    pending=target.with_suffix('.tmp')
    pending.write_text(json.dumps(names,ensure_ascii=False,separators=(',',':')),encoding='utf-8')
    pending.replace(target)
    print(len(names),'public game, software, and DLC titles',target.stat().st_size,'bytes')

if __name__=='__main__': main()
