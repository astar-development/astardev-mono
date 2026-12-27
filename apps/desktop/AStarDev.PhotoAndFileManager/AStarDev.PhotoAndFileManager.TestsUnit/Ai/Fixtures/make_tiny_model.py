"""Writes the tiny ONNX models the tests run instead of real ones (needs the onnx package): python3 make_tiny_model.py

tiny.onnx doubles a float vector. fake-clip-image.onnx takes CLIP's pixel_values and returns the mean of each colour plane as image_embeds,
so a test can run the CLIP stage without the 85 MB model.
"""
import onnx
from onnx import TensorProto, helper


def save(graph, path):
    model = helper.make_model(graph, opset_imports=[helper.make_opsetid("", 13)], producer_name="astardev-photomanager-tests")
    model.ir_version = 8
    onnx.checker.check_model(model)
    onnx.save(model, path)


save(helper.make_graph(
    [helper.make_node("Mul", ["input", "two"], ["output"])],
    "tiny",
    [helper.make_tensor_value_info("input", TensorProto.FLOAT, ["n"])],
    [helper.make_tensor_value_info("output", TensorProto.FLOAT, ["n"])],
    [helper.make_tensor("two", TensorProto.FLOAT, [1], [2.0])],
), "tiny.onnx")

save(helper.make_graph(
    [helper.make_node("GlobalAveragePool", ["pixel_values"], ["pooled"]), helper.make_node("Flatten", ["pooled"], ["image_embeds"])],
    "fake-clip-image",
    [helper.make_tensor_value_info("pixel_values", TensorProto.FLOAT, ["batch_size", 3, 224, 224])],
    [helper.make_tensor_value_info("image_embeds", TensorProto.FLOAT, ["batch_size", 3])],
), "fake-clip-image.onnx")
