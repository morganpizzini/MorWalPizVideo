using System.Text.Json;
using System.Text.Json.Serialization;
using MorWalPizVideo.Server.Models;

namespace MorWalPizVideo.Models.Converters
{
    /// <summary>
    /// Custom JSON converter for polymorphic CustomFormQuestion deserialization
    /// Handles the _t discriminator field to determine the concrete type
    /// </summary>
    public class CustomFormQuestionJsonConverter : JsonConverter<CustomFormQuestion>
    {
        private const string DiscriminatorPropertyName = "_t";

        public override CustomFormQuestion? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            // Clone the reader to peek at the JSON without consuming it
            var readerCopy = reader;
            
            if (readerCopy.TokenType != JsonTokenType.StartObject)
            {
                throw new JsonException("Expected StartObject token");
            }

            // Read through the object to find the discriminator
            string? discriminator = null;
            while (readerCopy.Read())
            {
                if (readerCopy.TokenType == JsonTokenType.EndObject)
                {
                    break;
                }

                if (readerCopy.TokenType == JsonTokenType.PropertyName)
                {
                    string? propertyName = readerCopy.GetString();
                    readerCopy.Read(); // Move to the value

                    if (propertyName == DiscriminatorPropertyName)
                    {
                        discriminator = ReadDiscriminator(ref readerCopy);
                        break;
                    }
                }
            }

            if (string.IsNullOrEmpty(discriminator))
            {
                throw new JsonException($"Missing discriminator field '{DiscriminatorPropertyName}' in CustomFormQuestion JSON");
            }

            // Deserialize to the appropriate concrete type based on discriminator
            return discriminator switch
            {
                "OpenQuestion" => JsonSerializer.Deserialize<OpenQuestion>(ref reader, options),
                "TextInputQuestion" => JsonSerializer.Deserialize<TextInputQuestion>(ref reader, options),
                "NumberQuestion" => JsonSerializer.Deserialize<NumberQuestion>(ref reader, options),
                "MultipleChoiceQuestion" => JsonSerializer.Deserialize<MultipleChoiceQuestion>(ref reader, options),
                "SingleChoiceQuestion" => JsonSerializer.Deserialize<SingleChoiceQuestion>(ref reader, options),
                "BooleanQuestion" => JsonSerializer.Deserialize<BooleanQuestion>(ref reader, options),
                "EmailQuestion" => JsonSerializer.Deserialize<EmailQuestion>(ref reader, options),
                _ => throw new JsonException($"Unknown discriminator value '{discriminator}' for CustomFormQuestion")
            };
        }

        private static string? ReadDiscriminator(ref Utf8JsonReader reader)
        {
            if (reader.TokenType == JsonTokenType.String)
            {
                return reader.GetString();
            }

            if (reader.TokenType == JsonTokenType.StartArray)
            {
                string? discriminator = null;
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                {
                    if (reader.TokenType != JsonTokenType.String)
                    {
                        throw new JsonException($"Discriminator array '{DiscriminatorPropertyName}' must contain only strings");
                    }

                    // MongoDB writes the inheritance hierarchy from base to concrete type.
                    discriminator = reader.GetString();
                }

                return discriminator;
            }

            throw new JsonException($"Discriminator field '{DiscriminatorPropertyName}' must be a string or an array of strings");
        }

        public override void Write(Utf8JsonWriter writer, CustomFormQuestion value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();

            // Write discriminator field
            writer.WriteString(DiscriminatorPropertyName, value switch
            {
                OpenQuestion => "OpenQuestion",
                TextInputQuestion => "TextInputQuestion",
                NumberQuestion => "NumberQuestion",
                MultipleChoiceQuestion => "MultipleChoiceQuestion",
                SingleChoiceQuestion => "SingleChoiceQuestion",
                BooleanQuestion => "BooleanQuestion",
                EmailQuestion => "EmailQuestion",
                _ => throw new JsonException($"Unknown CustomFormQuestion type: {value.GetType().Name}")
            });

            // Write all properties
            writer.WriteString("questionId", value.QuestionId);
            writer.WriteString("questionText", value.QuestionText);
            writer.WriteNumber("questionType", (int)value.QuestionType);
            writer.WriteBoolean("isRequired", value.IsRequired);
            writer.WriteNumber("order", value.Order);

            // Write type-specific properties
            if (value is MultipleChoiceQuestion mcq)
            {
                writer.WritePropertyName("options");
                JsonSerializer.Serialize(writer, mcq.Options, options);
            }
            else if (value is SingleChoiceQuestion scq)
            {
                writer.WritePropertyName("options");
                JsonSerializer.Serialize(writer, scq.Options, options);
            }

            writer.WriteEndObject();
        }
    }
}
