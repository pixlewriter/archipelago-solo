"""Everything the app says to archipelago.gg over the web."""
import http.client, http.cookiejar, json, re, socket, ssl, time, urllib.error, urllib.parse, urllib.request

SITE = "https://archipelago.gg"
AGENT = "ArchipelagoSolo/1.2"
TIMEOUT = 10
UPLOAD_TIMEOUT = 90


class Unreachable(ValueError):
    def __init__(self):
        super().__init__("archipelago.gg can't be reached.")


class RoomGone(ValueError):
    def __init__(self):
        super().__init__("This room no longer exists.")


def room_id(link, site=SITE):
    """The room in a link, which has to be exactly a room at this website."""
    link = link.strip()
    try:
        u = urllib.parse.urlsplit(link)
        found = re.fullmatch(r"/room/([A-Za-z0-9_-]+)/?", u.path)
        if f"{u.scheme}://{u.netloc}" == site and found:
            return found[1]
    except ValueError:
        pass
    raise ValueError("That isn't a room link. It looks like https://archipelago.gg/room/…")


class Website:
    def __init__(self, site=SITE, session=None):
        self.site, self.session = site, session
        self.host = urllib.parse.urlsplit(site).hostname
        self.secure = site.startswith("https:")
        import certifi
        self.opener = urllib.request.build_opener(
            urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()),
            urllib.request.HTTPSHandler(context=ssl.create_default_context(cafile=certifi.where())))

    def ask(self, path, data=None, headers=None, timeout=None):
        """The page and the address it ended up at. A page that isn't there is a KeyError."""
        request = urllib.request.Request(self.site + path, data, {"User-Agent": AGENT} | (headers or {}))
        try:
            with self.opener.open(request, timeout=timeout or TIMEOUT) as r:
                return r.read(), r.geturl()
        except urllib.error.HTTPError as e:
            e.close()
            if e.code == 404:
                raise KeyError(path) from None
            raise Unreachable from None
        except (OSError, http.client.HTTPException, ValueError):
            raise Unreachable from None

    def sign_in(self, session):
        """Makes this the owner of what is uploaded. The address holds the session, so it stays out of errors."""
        try:
            self.ask(f"/session/{session}")
        except KeyError:
            raise Unreachable from None

    def owned(self, what):
        found = self.data(what)
        if not isinstance(found, list):
            raise Unreachable
        return found

    def upload(self, name, data):
        """Hosts a game and gives its page at the website."""
        import uuid
        edge = uuid.uuid4().hex
        body = (f'--{edge}\r\nContent-Disposition: form-data; name="file"; filename="{name}"\r\nContent-Type: application/zip\r\n\r\n'.encode()
                + data + f"\r\n--{edge}--\r\n".encode())
        _, at = self.ask("/uploads", body, {"Content-Type": f"multipart/form-data; boundary={edge}"}, UPLOAD_TIMEOUT)
        return self.made("seed", at)

    def new_room(self, seed):
        return self.made("room", self.ask(f"/new_room/{seed}")[1])

    def made(self, what, address):
        """The website answers by moving on to the page of what it made."""
        found = re.fullmatch(rf"/{what}/([A-Za-z0-9_-]+)", urllib.parse.urlsplit(address).path)
        if not found:
            raise Unreachable
        return found[1]

    def data(self, path):
        body, _ = self.ask("/api/" + path)
        try:
            return json.loads(body)
        except ValueError:
            raise Unreachable from None

    def room(self, room):
        try:
            d = self.data(f"room_status/{room}")
            return {"room": room, "tracker": str(d["tracker"]), "port": int(d["last_port"] or 0),
                    "players": [{"name": str(n), "game": str(g)} for n, g in d["players"]]}
        except KeyError as e:
            if e.args[0] == f"/api/room_status/{room}":
                raise RoomGone from None
            raise Unreachable from None
        except (TypeError, ValueError) as e:
            raise e if isinstance(e, Unreachable) else Unreachable from None

    def wake(self, room, limit=60):
        """Opens the room's page, which starts a sleeping room, and gives its port once something answers there."""
        end = time.monotonic() + limit
        self.open_page(room)
        while True:
            port = self.room(room)["port"]
            if port > 0 and self.answers(port):
                return port
            if time.monotonic() > end:
                raise Unreachable
            if port == -1:  # it failed to start
                self.open_page(room)
            time.sleep(2 if self.secure else 0.3)

    def open_page(self, room):
        try:
            self.ask(f"/room/{room}")
        except KeyError:
            raise RoomGone from None

    def answers(self, port):
        try:
            socket.create_connection((self.host, port), 5).close()
            return True
        except OSError:
            return False
