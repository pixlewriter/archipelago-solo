# HITMAN on the Mac

HITMAN needs a local server, [Peacock](https://github.com/thepeacockproject/Peacock), and a patcher that
points the game at it. This was tested with game version 3.300.1 and Peacock 8.11.0. A game update can
stop the patcher from working until Peacock supports it.

1. **Peacock** in `~/Peacock-AP`, so that `~/Peacock-AP/chunk0.js` exists. Use a copy just for
   Archipelago, because the plugin replaces the normal unlocks. It runs with Node.js, from nvm or Homebrew.
2. **The HITMAN world**: from [its releases](https://github.com/BenDipp/Archipelago/releases), put
   `hitman_woa.apworld` in `~/Archipelago/custom_worlds` and `archipelago.plugin.js` in `~/Peacock-AP/plugins`.
3. **The two add-ons here**: copy them into `~/Peacock-AP/plugins`.
   - `mac-text.plugin.js` fills in Peacock's menu text, which the Mac game can't load. English only.
   - `solo-mission.plugin.js` tells the corner list which mission you're on.
4. **The patcher**: build it from Peacock's source, with the change in `mac-patcher.patch`. Without that
   change, macOS 27 can't resolve the address the game is given.

       git clone --branch v8.11.0 https://github.com/thepeacockproject/Peacock.git ~/peacock-src
       cd ~/peacock-src
       git apply <this folder>/peacock/mac-patcher.patch
       cmake -S patcher-darwin -B patcher-darwin/build -DCMAKE_BUILD_TYPE=Release
       cmake --build patcher-darwin/build

5. **Item popups and the corner list**, from this folder:

       mkdir -p ~/HITMAN-Archipelago/"Item Popups"
       cp item-popups/*.py ~/HITMAN-Archipelago/"Item Popups"/
       swiftc -O item-popups/popup.swift -o ~/HITMAN-Archipelago/"Item Popups"/popup
       swiftc -O item-popups/item-list.swift -o ~/HITMAN-Archipelago/"Item Popups"/item-list

The app asks for your Mac password each time, because the patcher changes a running program. macOS shows
that box; the app never sees the password.

Playing modded HITMAN is at your own risk.
