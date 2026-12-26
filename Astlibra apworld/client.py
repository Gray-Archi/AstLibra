"""The AstLibra Client: connects to the Archipelago server and to the running game."""
import asyncio
import zlib

import Utils
from CommonClient import (ClientCommandProcessor, CommonContext, get_base_parser, gui_enabled, handle_url_arg, logger,
                          server_loop)
from NetUtils import ClientStatus

from .data import GAME_NAME
from .memory import GameError, GameMemory, WindowsGameMemory
from .sync import GameSync

POLL_SECONDS = 0.015


class AstLibraCommandProcessor(ClientCommandProcessor):
    ctx: "AstLibraContext"

    def _cmd_game(self) -> bool:
        """Show whether the client is connected to AstLibra."""
        self.output(self.ctx.game_status)
        return True


class AstLibraContext(CommonContext):
    game = GAME_NAME
    command_processor = AstLibraCommandProcessor
    items_handling = 0b111  # the server sends every item, including the ones from our own world
    want_slot_data = True

    def __init__(self, server_address: str | None, password: str | None) -> None:
        super().__init__(server_address, password)
        self.game_status = "Not connected to AstLibra."
        self.seed_tag = 0  # kept after a disconnect, so chests still work while the connection is down
        self.randomized_karon: list[int] = []
        self.multipliers: dict[str, int] = {}
        self.starting_crystals = 0
        self.sent: set[int] = set()
        self.logged_in = False

    async def server_auth(self, password_requested: bool = False) -> None:
        if password_requested and not self.password:
            await super().server_auth(password_requested)
        await self.get_username()
        await self.send_connect()

    def on_package(self, cmd: str, args: dict) -> None:
        if cmd == "Connected":
            name = f"{self.server_seed_name}/{self.team}/{self.slot}"
            self.seed_tag = zlib.crc32(name.encode()) & 0x7FFFFFFF or 1
            self.randomized_karon = args["slot_data"]["randomized_karon"]
            self.multipliers = args["slot_data"]["multipliers"]
            self.starting_crystals = args["slot_data"]["starting_crystals"]
            self.sent.clear()
            self.logged_in = True

    async def connection_closed(self) -> None:
        self.logged_in = False
        await super().connection_closed()

    def make_gui(self):
        ui = super().make_gui()
        ui.base_title = "Archipelago AstLibra Client"
        return ui

    def set_game_status(self, text: str) -> None:
        if text != self.game_status:
            self.game_status = text
            logger.info(text)

    async def report(self, collected: set[int]) -> None:
        """Tell the server about collected checks, and about the goal once they are all done."""
        new = (collected & self.server_locations) - self.checked_locations - self.sent
        if new:
            self.sent |= new
            await self.send_msgs([{"cmd": "LocationChecks", "locations": sorted(new)}])
        if not self.finished_game and self.server_locations and self.server_locations <= self.checked_locations:
            self.finished_game = True
            await self.send_msgs([{"cmd": "StatusUpdate", "status": ClientStatus.CLIENT_GOAL}])


async def game_loop(ctx: AstLibraContext, open_game=WindowsGameMemory) -> None:
    memory: GameMemory | None = None
    while not ctx.exit_event.is_set():
        try:
            if memory is None:
                memory = open_game()
                sync = GameSync(memory, logger.info)
                ctx.set_game_status("Connected to AstLibra.")
            if ctx.seed_tag:
                sync.randomized_karon = frozenset(ctx.randomized_karon)
                sync.starting_crystals = ctx.starting_crystals
                for name, value in ctx.multipliers.items():
                    setattr(sync, name, value)
                collected = sync.step(ctx.seed_tag, [item.item for item in ctx.items_received], ctx.logged_in)
                if ctx.logged_in:
                    await ctx.report(collected)
            await asyncio.sleep(POLL_SECONDS)
        except GameError as error:
            ctx.set_game_status(str(error))
            if memory is not None:
                memory.close()
                memory = None
            await asyncio.sleep(2)
        except Exception:
            logger.exception("The AstLibra Client ran into a problem and will try again.")
            await asyncio.sleep(2)
    if memory is not None:
        memory.close()


async def main(args) -> None:
    ctx = AstLibraContext(args.connect, args.password)
    ctx.auth = args.name
    ctx.server_task = asyncio.create_task(server_loop(ctx), name="server loop")
    if gui_enabled:
        ctx.run_gui()
    ctx.run_cli()
    if Utils.is_windows:
        game_task = asyncio.create_task(game_loop(ctx), name="game loop")
    else:
        game_task = None
        logger.info("AstLibra can only be reached on Windows.")
    await ctx.exit_event.wait()
    if game_task:
        await game_task
    await ctx.shutdown()


def launch_client(*args: str) -> None:
    import colorama
    Utils.init_logging("AstLibraClient")
    parser = get_base_parser()
    parser.add_argument("--name", default=None, help="Slot name to connect as.")
    parser.add_argument("url", nargs="?", help="Archipelago connection url")
    colorama.just_fix_windows_console()
    asyncio.run(main(handle_url_arg(parser.parse_args(args))))
    colorama.deinit()
