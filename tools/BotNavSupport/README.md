# BHOP BotNavSupport 1.0.0

A Linux-only, build-pinned fix for replay bots on BHOP maps without usable navigation.
It applies only the six-byte BotNavIgnore patch from
[CS2Fixes 687f51a](https://github.com/Source2ZE/CS2Fixes/blob/687f51acb2b717218f6e1e42710f14cfd58a1960/gamedata/cs2fixes.jsonc).
No movement, subtick, water, push, gravity or damage hooks are installed.
GPL-3.0, as the parent project and upstream.

The entire server library SHA256, file offset, original opcode, executable mapping
and live bytes must match. A changed build or another patch owner leaves support
unavailable. Unload restores only this module's unchanged bytes. Do not install
other BotNavIgnore patches alongside it. The deployment is bound to BHOP_SERVER_ID=12.

Build with the pinned SDK and locked restore. Deploy BhopBotNavSupport.dll under
addons/counterstrikesharp/plugins/BhopBotNavSupport. Console-only
css_bhop_botnav_status reports state. The capability bhop:botnav_ready returns
false while initializing, unavailable or stopped; ranked admission must require it.
After a server binary update, audit the new upstream signature and disassembly,
then update the pin and repeat the native bot playback check. Never broaden a
signature or apply an unverified offset automatically.
