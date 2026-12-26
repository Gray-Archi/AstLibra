"""Archipelago world for AstLibra Revision (test version: some checks)."""
from worlds.LauncherComponents import Component, Type, components, launch

from .data import GAME_NAME
from .world import AstLibraWorld as AstLibraWorld


def run_client(*args: str) -> None:
    from .client import launch_client
    launch(launch_client, name="AstLibra Client", args=args)


components.append(Component("AstLibra Client", func=run_client, game_name=GAME_NAME,
                            component_type=Type.CLIENT, supports_uri=True))
