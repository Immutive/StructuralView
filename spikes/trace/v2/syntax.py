"""C# syntax only. Never execute code from earlier revisions."""
from difflib import SequenceMatcher
from tree_sitter import Language, Parser
import tree_sitter_c_sharp

PARSER = Parser(Language(tree_sitter_c_sharp.language()))
MEMBERS = {"method_declaration", "property_declaration", "constructor_declaration",
           "record_declaration", "class_declaration", "struct_declaration",
           "interface_declaration", "enum_declaration"}


def nodes(root):
    stack = [root]
    while stack:
        node = stack.pop()
        yield node
        stack.extend(reversed(node.named_children))


def parse(source):
    return PARSER.parse(source.encode()).root_node


def names(source, lines=None):
    result = set()
    for node in nodes(parse(source)):
        if node.type == "identifier":
            if lines is not None and node.start_point.row not in lines:
                continue
            name = node.text.decode()
        elif lines is not None and node.type in MEMBERS:
            if lines.isdisjoint(range(node.start_point.row, node.end_point.row+1)):
                continue
            ident = node.child_by_field_name("name")
            if not ident:
                continue
            name = ident.text.decode()
        else:
            continue
        if name[:1].isupper():
            result.add(name)
    return result


def changed(before, after):
    left, right = set(), set()
    for op, a, b, c, d in SequenceMatcher(None, before.splitlines(), after.splitlines(),
                                           autojunk=False).get_opcodes():
        if op != "equal":
            left.update(range(a,b))
            right.update(range(c,d))
    return names(before,left) | names(after,right)
