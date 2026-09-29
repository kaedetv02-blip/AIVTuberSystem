import importlib.util
import bpy

spec = importlib.util.spec_from_file_location("seated_blender_mcp", r"C:\Users\kaede\AppData\Local\Temp\seated-emotions-blender-mcp\addon.py")
addon = importlib.util.module_from_spec(spec)
spec.loader.exec_module(addon)
addon.register()
server = addon.BlenderMCPServer(host="127.0.0.1", port=9877)
server.start()
print("SEATED_EMOTIONS_MCP_READY", flush=True)
