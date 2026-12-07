"""Index published LiveSplit integration names and project links for offline lookup."""
import argparse
import json
from pathlib import Path
from urllib.parse import urlsplit
from urllib.request import urlopen
from xml.etree import ElementTree

SOURCE = "https://raw.githubusercontent.com/LiveSplit/LiveSplit.AutoSplitters/master/LiveSplit.AutoSplitters.xml"
PROJECT = "https://github.com/LiveSplit/LiveSplit.AutoSplitters"

def project_url(item):
    for value in [item.findtext('Website') or '',item.findtext('./URLs/URL') or '']:
        u = urlsplit(value.strip())
        if u.scheme not in ('http','https') or not u.hostname or u.username or u.password:
            continue
        path = u.path.strip('/').split('/')
        if u.hostname in ('github.com','raw.githubusercontent.com') and len(path)>=2:
            return 'https://github.com/'+'/'.join(path[:2])
        if u.hostname in ('gist.github.com','gist.githubusercontent.com') and len(path)>=2:
            return 'https://gist.github.com/'+'/'.join(path[:2])
        if u.hostname in ('speedrun.com','www.speedrun.com','livesplit.org','www.livesplit.org') and u.scheme=='https':
            return u.geturl()
    return PROJECT

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument('--xml',type=Path,help='Use a saved copy of the public upstream XML')
    p.add_argument('--out',type=Path,default=Path(__file__).resolve().parents[1]/'companion-src/assets/route-directory.json')
    args=p.parse_args()
    if args.xml: root=ElementTree.parse(args.xml).getroot()
    else:
        with urlopen(SOURCE,timeout=30) as response:root=ElementTree.fromstring(response.read())
    games=set()
    for entry in root.findall('AutoSplitter'):
        url=project_url(entry)
        for title in entry.findall('./Games/Game'):
            if title.text and title.text.strip():
                games.add((title.text.strip(),url))
    if not games:raise ValueError("No upstream games found")
    data={'source':PROJECT,'games':[{'name':name,'url':url} for name,url in sorted(games,key=lambda x:(x[0].casefold(),x[1]))]}
    args.out.write_text(json.dumps(data,ensure_ascii=False,separators=(',',':'))+'\n',encoding='utf-8')
    print(len(games),'game and project pairs,',len({g[0] for g in games}),'distinct game labels')

if __name__=='__main__':main()
