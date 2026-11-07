"""Read the installed game's serialized NetChat layout for independent UI checks."""
from pathlib import Path
import hashlib
import json
import struct
import UnityPy


def export_reference(game: Path, destination: Path):
    data = game / 'Human_Data'
    scripts_env = UnityPy.load(str(data / 'globalgamemanagers.assets'))
    scripts = next(f for f in scripts_env.files.values() if hasattr(f, 'objects')).objects
    scene_env = UnityPy.load(str(data / 'sharedassets0.assets'))
    scene = next(f for f in scene_env.files.values() if hasattr(f, 'objects'))

    def tree(pointer):
        assert pointer['m_FileID'] == 0
        return scene.objects[pointer['m_PathID']].read_typetree(check_read=False)

    def components(go):
        return [scene.objects[p['component']['m_PathID']] for p in go['m_Component']]

    def script_name(obj):
        if obj.type.name != 'MonoBehaviour':
            return ''
        pointer = obj.read_typetree(check_read=False)['m_Script']
        assert pointer['m_FileID'] == 1
        return scripts[pointer['m_PathID']].read_typetree()['m_ClassName']

    def rect(go):
        obj = next(o for o in components(go) if o.type.name == 'RectTransform')
        value = obj.read_typetree()
        return dict(anchorMin=value['m_AnchorMin'], anchorMax=value['m_AnchorMax'],
                    pivot=value['m_Pivot'], anchoredPosition=value['m_AnchoredPosition'], sizeDelta=value['m_SizeDelta'])

    def graphic(go):
        raw = next(o for o in components(go) if script_name(o) == 'Image').get_raw_data()
        return dict(zip(('r', 'g', 'b', 'a'), struct.unpack_from('<4f', raw, 44)))

    native_go = next(o.read_typetree() for o in scene.objects.values()
                     if o.type.name == 'GameObject' and o.read().m_Name == 'NetChat')
    native = next(o for o in components(native_go) if script_name(o) == 'NetChat')
    raw = native.get_raw_data()
    colors = struct.unpack_from('<i', raw, 32)[0]
    assert 0 < colors < 64
    pointers = [dict(zip(('m_FileID', 'm_PathID'), struct.unpack_from('<iq', raw, 36 + colors * 16 + i * 12))) for i in range(4)]
    input_component, text_component, received_go, _ = map(tree, pointers)
    input_go = tree(input_component['m_GameObject'])
    text_go = tree(text_component['m_GameObject'])
    text_raw = scene.objects[pointers[1]['m_PathID']].get_raw_data()
    # Unity UI's Graphic prefix: base, material, color, raycast flag,
    # empty persistent cull calls and the serialized event type name.
    assert struct.unpack_from('<i', text_raw, 64)[0] == 0
    typename_size = struct.unpack_from('<i', text_raw, 68)[0]
    font_start = (72 + typename_size + 3) & ~3
    font_size, font_style = struct.unpack_from('<ii', text_raw, font_start + 12)
    alignment = struct.unpack_from('<i', text_raw, font_start + 32)[0]
    line_spacing = struct.unpack_from('<f', text_raw, font_start + 52)[0]
    assert 8 <= font_size <= 40 and 0 <= alignment <= 8 and .1 <= line_spacing <= 5
    native_rect = next(o.read_typetree() for o in components(native_go) if o.type.name == 'RectTransform')
    canvas_go = tree(tree(native_rect['m_Father'])['m_GameObject'])
    scaler = next(o for o in components(canvas_go) if script_name(o) == 'CanvasScaler').get_raw_data()
    resolution = struct.unpack_from('<2f', scaler, 44)
    result = dict(chat=rect(native_go), area=rect(received_go), text=rect(text_go), input=rect(input_go),
                  background=graphic(received_go), inputBackground=graphic(input_go),
                  fontSize=font_size, fontStyle=font_style, alignment=alignment, lineSpacing=line_spacing,
                  textColor=dict(zip(('r', 'g', 'b', 'a'), struct.unpack_from('<4f', text_raw, 44))),
                  referenceResolution=dict(zip(('x', 'y'), resolution)), matchWidthOrHeight=struct.unpack_from('<f', scaler, 56)[0])
    destination.write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding='utf-8')
    with (data / 'sharedassets0.assets').open('rb') as source:
        digest = hashlib.file_digest(source, 'sha256').hexdigest()
    return dict(source=str(data / 'sharedassets0.assets'), sha256=digest, fontSize=font_size, alignment=alignment)
