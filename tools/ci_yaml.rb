# Read one GitHub Actions YAML document as JSON, without YAML 1.1's implicit
# booleans (notably the key `on`). Reject duplicate keys, aliases and tags.
require 'json'
require 'psych'

def materialize(node)
  case node
  when Psych::Nodes::Scalar
    raise ArgumentError, 'unexpected YAML tag' if node.tag
    node.value
  when Psych::Nodes::Sequence
    raise ArgumentError, 'unexpected YAML tag' if node.tag
    node.children.map { |child| materialize(child) }
  when Psych::Nodes::Mapping
    raise ArgumentError, 'unexpected YAML tag' if node.tag
    node.children.each_slice(2).with_object({}) do |(key, value), result|
      raise ArgumentError, 'mapping keys must be scalar' unless key.is_a?(Psych::Nodes::Scalar)
      key = materialize(key)
      raise ArgumentError, 'duplicate YAML key or merge' if key == '<<' || result.key?(key)
      result[key] = materialize(value)
    end
  else
    raise ArgumentError, 'unexpected YAML node'
  end
end

documents = Psych.parse_stream(STDIN.read).children
raise ArgumentError, 'one YAML document required' unless documents.length == 1
STDOUT.write(JSON.generate(materialize(documents.first.root)))
