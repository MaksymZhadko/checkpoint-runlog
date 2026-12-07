"""Refresh offline Steam achievement definitions for AppIDs in a local library export."""
import argparse
from concurrent.futures import ThreadPoolExecutor
import json
import os
from pathlib import Path
import re
import tempfile
import time
from urllib.request import Request, urlopen
from urllib.error import HTTPError

DEFAULT = Path(__file__).resolve().parents[1] / "companion-src/assets/goal-catalog"

def write_json(path, value):
    with tempfile.NamedTemporaryFile("w", encoding="utf-8", dir=path.parent, delete=False) as stream:
        json.dump(value, stream, ensure_ascii=False, separators=(",", ":"))
        stream.write("\n")
    os.replace(stream.name, path)

def fetch(game, directory, force):
    app = str(game.get("appId", game.get("appid", "")))
    if not re.fullmatch(r"[1-9][0-9]{0,9}", app) or int(app) > 4294967295:
        return ("invalid AppID", "")
    path = directory / (app + ".json")
    if not force and path.exists():
        return ("cached", app)
    title = (game.get("name") or "Steam app " + app).strip()
    req = Request("https://api.steampowered.com/IPlayerService/GetGameAchievements/v1/?appid=" + app + "&language=english",
                  headers={"User-Agent": "Checkpoint-Route-Catalog/1.2"})
    for attempt in range(3):
        try:
            with urlopen(req, timeout=20) as response:
                if response.headers.get("x-eresult", "1") != "1":
                    return ("Steam unavailable", app)
                data = json.load(response).get("response", {})
            definitions = data.get("achievements")
            if not isinstance(definitions, list) or not definitions:
                return ("no achievement list returned", app)
            rows = []
            identifiers = set()
            for item in definitions:
                if item.get("archived"):
                    continue
                api_id = item["internal_name"]
                if not isinstance(api_id, str) or not api_id or api_id in identifiers:
                    raise ValueError("ambiguous Steam achievement ID")
                identifiers.add(api_id)
                rows.append({"id": api_id, "name": item.get("localized_name") or api_id,
                             "description": item.get("localized_desc") or ""})
            if not rows:
                return ("no active definitions", app)
            write_json(path, {"appId": app, "name": title, "achievements": rows})
            return ("catalog saved", app)
        except HTTPError as error:
            if error.code not in (429, 502, 503, 504) or attempt == 2:
                return ("Steam HTTP " + str(error.code), app)
            delay = error.headers.get("Retry-After", "")
            if delay.isdigit() and int(delay) > 30:
                return ("Steam rate limited", app)
            time.sleep(max(2**attempt, int(delay) if delay.isdigit() else 0))
        except (OSError, ValueError, KeyError) as error:
            return (type(error).__name__, app)

def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument("inventory", type=Path, help="Local JSON with [{appId,name}] or Valve GetOwnedGames response")
    p.add_argument("--out", default=DEFAULT, type=Path)
    p.add_argument("--force", action="store_true", help="Refresh previously saved definitions")
    args = p.parse_args()
    raw = json.loads(args.inventory.read_text(encoding="utf-8-sig"))
    items = raw if isinstance(raw, list) else raw.get("response", raw).get("games")
    if not isinstance(items,list) or any(not isinstance(item,dict) for item in items):
        p.error("Expected a JSON game list or GetOwnedGames response with game objects.")
    games = {str(x.get("appId", x.get("appid",""))):x for x in items}
    args.out.mkdir(parents=True,exist_ok=True)
    counts={}
    with ThreadPoolExecutor(max_workers=3) as pool:
        for status, app in pool.map(lambda g:fetch(g,args.out,args.force),games.values()):
            counts[status]=counts.get(status,0)+1
            if status not in {"cached","catalog saved"}:
                print(app,status,flush=True)
    index=[]
    for path in sorted(args.out.glob("*.json")):
        if path.stem.isdecimal():
            game=json.loads(path.read_text(encoding="utf-8"))
            index.append({"appId":game["appId"],"name":game["name"],"count":len(game["achievements"])})
    index.sort(key=lambda x:x["name"].casefold())
    write_json(args.out/"index.json",index)
    print(json.dumps(counts,sort_keys=True), "Total catalogs",len(index),"goals",sum(x["count"] for x in index))

if __name__=="__main__":
    main()
