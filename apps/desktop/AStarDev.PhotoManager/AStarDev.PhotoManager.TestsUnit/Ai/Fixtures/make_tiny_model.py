"""Writes tiny.onnx: a one-node model that doubles a float vector, so tests can run ONNX Runtime without a real model.

Run with: python3 make_tiny_model.py (needs the onnx package).
"""
import onnx
from onnx import TensorProto, helper

two = helper.make_tensor("two", TensorProto.FLOAT, [1], [2.0])
graph = helper.make_graph(
    [helper.make_node("Mul", ["input", "two"], ["output"])],
    "tiny",
    [helper.make_tensor_value_info("input", TensorProto.FLOAT, ["n"])],
    [helper.make_tensor_value_info("output", TensorProto.FLOAT, ["n"])],
    [two],
)
model = helper.make_model(graph, opset_imports=[helper.make_opsetid("", 13)], producer_name="astardev-photomanager-tests")
model.ir_version = 8
onnx.checker.check_model(model)
onnx.save(model, "tiny.onnx")
