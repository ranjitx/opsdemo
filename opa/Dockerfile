FROM openpolicyagent/opa:1.23.3-static
COPY policy.rego /policies/policy.rego
EXPOSE 8181
ENTRYPOINT ["/opa"]
CMD ["run", "--server", "--addr=0.0.0.0:8181", "/policies/policy.rego"]
