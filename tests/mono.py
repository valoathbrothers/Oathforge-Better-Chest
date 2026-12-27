"""Host just the offline checks in a fresh Mono process. No game entry point."""
from ctypes import CDLL, CFUNCTYPE, POINTER, c_char_p as string, c_void_p as ptr, c_int, c_float
from hashlib import sha256
from pathlib import Path
import os
import sys

managed, core = map(Path, sys.argv[1:])
runtime = managed.parents[1] / 'MonoBleedingEdge'
mono = runtime / 'EmbedRuntime' / 'mono-2.0-bdwgc.dll'
root = Path(__file__).resolve().parents[1]
runner = root / 'obj' / 'OfflineChecks.exe'
if sha256(mono.read_bytes()).hexdigest() != '61fe54f7274ac8b607bc0598219bc1939664c558b03800ba54890e46c83268cf':
    raise RuntimeError('Review the installed Mono runtime before running the offline checks.')
for key in list(os.environ):
    if key.upper().startswith(('MONO_', 'MONOMOD_', 'DOORSTOP_', 'BEPINEX_', 'HARMONY_')):
        del os.environ[key]
os.chdir(runner.parent)
dll = CDLL(str(mono))


def api(name, result, *args):
    fn = getattr(dll, 'mono_' + name)
    fn.restype, fn.argtypes = result, args
    return fn


def encode(value):
    return str(value).encode('utf-8')


api('set_dirs', None, string, string)(encode(managed), encode(runtime / 'etc'))
api('set_assemblies_path', None, string)(b';'.join(map(encode, (managed, core, root / 'build'))))
api('config_parse', None, string)(None)
domain = api('jit_init_version', ptr, string, string)(b'ChestOffline', b'v4.0.30319')
if not domain:
    raise RuntimeError('Mono initialization failed')
try:
    # Player initializes animation IDs when Mono compiles Inventory. The offline
    # process has no animator and never plays an animation.
    animator_id = CFUNCTYPE(c_int, ptr)(lambda name: 0)
    api('add_internal_call', None, string, ptr)(b'UnityEngine.Animator::StringToHash_Injected', animator_id)
    object_offset = CFUNCTYPE(c_int)(lambda: 0)
    api('add_internal_call', None, string, ptr)(b'UnityEngine.Object::GetOffsetOfInstanceIDInCPlusPlusObject', object_offset)
    # Mono resolves these native imports when compiling the wrappers, even
    # though the fixture supplies their managed values. Fail if any is called.
    def unexpected(*args):
        print("A UI fixture attempted native Unity access", file=sys.stderr, flush=True)
        os._exit(2)

    get_transform = CFUNCTYPE(ptr, ptr)(unexpected)
    no_native_ui = CFUNCTYPE(None, ptr, ptr)(unexpected)
    no_clock = CFUNCTYPE(c_float)(unexpected)
    no_destroy = CFUNCTYPE(None, ptr, c_float)(unexpected)
    register = api('add_internal_call', None, string, ptr)
    register(b'UnityEngine.Component::get_transform_Injected', get_transform)
    register(b'UnityEngine.Time::get_time', no_clock)
    register(b'UnityEngine.Time::get_deltaTime', no_clock)
    register(b'UnityEngine.Object::Destroy_Injected', no_destroy)
    for prop in ('RectTransform::get_rect', 'RectTransform::get_sizeDelta', 'RectTransform::set_sizeDelta',
                 'Transform::get_localScale', 'Transform::set_localScale'):
        register(encode('UnityEngine.' + prop + '_Injected'), no_native_ui)
    assembly = api('domain_assembly_open', ptr, ptr, string)(domain, encode(runner))
    if not assembly:
        raise RuntimeError('Missing test executable')
    args = (string * 2)(encode(runner), None)
    sys.exit(api('jit_exec', c_int, ptr, ptr, c_int, POINTER(string))(domain, assembly, 1, args))
finally:
    api('jit_cleanup', None, ptr)(domain)
