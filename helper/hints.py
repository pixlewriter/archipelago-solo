"""Hints for a solo run. Listens to the game server beside the game, and asks for a hint when the app says so.

It joins as a viewer, so it can't send checks. It ends when the app tells it to, or when the app is gone.
"""
import argparse, asyncio, json, os, sys, threading

from websockets.asyncio.client import connect
from websockets.exceptions import WebSocketException

from hint_desk import HintDesk, wanted


def tell(**what):
    print(json.dumps(what), flush=True)


async def talk(ws, name, desk):
    about, names, players = {}, {}, {}

    async def send(*commands):
        await ws.send(json.dumps(commands))
    async for message in ws:
        for c in json.loads(message):
            desk.hear(c)
            match c["cmd"]:
                case "RoomInfo":
                    about = c
                    await send({"cmd": "Connect", "password": None, "game": "", "name": name, "uuid": f"hints-{os.getpid()}",
                                "tags": ["AP", "TextOnly", "NoText"], "version": c["version"], "items_handling": 7, "slot_data": False})
                case "ConnectionRefused":
                    return print(f"The server said no: {c.get('errors')}", file=sys.stderr, flush=True)
                case "Connected":
                    players = {int(k): v for k, v in c["slot_info"].items()}
                    await desk.signed_in(send, about, c)
                    await send({"cmd": "GetDataPackage", "games": sorted({p["game"] for p in players.values()})})
                case "DataPackage":
                    for game, p in c["data"]["games"].items():
                        names[game] = ({v: k for k, v in p["item_name_to_id"].items()}, {v: k for k, v in p["location_name_to_id"].items()})
                    desk.named(names, players)


async def main():
    p = argparse.ArgumentParser()
    p.add_argument("--port", type=int, required=True)
    p.add_argument("--name", required=True)
    args = p.parse_args()
    loop, desk = asyncio.get_running_loop(), HintDesk(tell)

    def listen():
        for line in sys.stdin:
            if line.strip() == "/exit":
                break
            if (item := wanted(line)) is not None:
                asyncio.run_coroutine_threadsafe(desk.ask(item), loop)
        os._exit(0)
    threading.Thread(target=listen, daemon=True).start()
    delay = 1
    while True:
        try:
            async with connect(f"ws://localhost:{args.port}", max_size=None, open_timeout=10, close_timeout=1) as ws:
                delay = 1
                await talk(ws, args.name, desk)
        except (OSError, WebSocketException, asyncio.TimeoutError):
            pass
        desk.dropped()
        await asyncio.sleep(delay)
        delay = min(30, delay * 2)


if __name__ == "__main__":
    asyncio.run(main())
